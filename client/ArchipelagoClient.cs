// Archipelago protocol: https://github.com/ArchipelagoMW/Archipelago/blob/main/docs/network%20protocol.md
// All public methods and event handlers must be called from Unity's main thread; call Update every frame.
// The transport uses the Unity Mono profile's System.Net.WebSockets.ClientWebSocket and Newtonsoft.Json.
// Pending checks are memory-resident until the host saves ExportPendingChecks() separately from game saves.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ConbunnArchipelago
{
    public sealed class ArchipelagoItem
    {
        public int Index { get; internal set; }
        public long ItemId { get; internal set; }
        public long LocationId { get; internal set; }
        public int SourceSlot { get; internal set; }
        public int Flags { get; internal set; }
        public string ItemName { get; internal set; }
        public string LocationName { get; internal set; }
        public string SourcePlayer { get; internal set; }
    }

    // Serialize this in a mod-owned per-seed file. Never include the connection password.
    public sealed class PendingChecksSnapshot
    {
        public string SeedName { get; set; }
        public int Team { get; set; }
        public int Slot { get; set; }
        public long[] Locations { get; set; }
    }

    public sealed class ArchipelagoClient : IDisposable
    {
        public const string GameName = "Conbunn Cardboard (Snail Version)";
        public enum ConnectionState { Disconnected, Connecting, Connected, Reconnecting, Error }

        public ConnectionState State { get; private set; }
        public string Status { get; private set; }
        public string SeedName { get; private set; }
        public int Team { get; private set; }
        public int Slot { get; private set; }
        public JObject SlotData { get; private set; }
        // Player slots in the seed (groups and spectators don't count). 0 until the server says.
        public int PlayerSlots { get; private set; }
        public bool IsConnected { get { return State == ConnectionState.Connected; } }
        public bool HasSession { get { return boundSeed != null; } }
        public string ServerAddress { get { return address == null ? "" : address.ToString(); } }
        public long[] CheckedLocations { get { return checkedLocations.ToArray(); } }
        public long[] MissingLocations { get { return missingLocations.ToArray(); } }
        public long[] PendingLocations { get { return pendingLocations.ToArray(); } }
        // Rebuilt from the server's authoritative indexed item stream; safe for reconstructing progression.
        public ArchipelagoItem[] Inventory { get { return inventory.ToArray(); } }

        public event Action<ConnectionState, string> StateChanged;
        public event Action SessionConnected;
        public event Action LocationsChanged;
        public event Action PendingChecksChanged;
        public event Action InventoryChanged;
        // Fires only for new items after initial inventory synchronization, never for history on login/reconnect.
        public event Action<ArchipelagoItem> ItemReceived;
        public event Action<ArchipelagoItem, string> ItemSent;
        private readonly HashSet<long> notifiedSends = new HashSet<long>();
        // Fired once the server acknowledges a pending local location, not merely when sent.
        public event Action<long, string> LocationAcknowledged;
        public event Action<string> Error;

        private readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        private readonly Dictionary<int, string> playerNames = new Dictionary<int, string>();
        private readonly Dictionary<int, string> playerGames = new Dictionary<int, string>();
        private readonly Dictionary<string, Dictionary<long, string>> itemNames = new Dictionary<string, Dictionary<long, string>>();
        private readonly Dictionary<string, Dictionary<long, string>> locationNames = new Dictionary<string, Dictionary<long, string>>();
        private readonly HashSet<long> checkedLocations = new HashSet<long>();
        private readonly HashSet<long> missingLocations = new HashSet<long>();
        private readonly HashSet<long> pendingLocations = new HashSet<long>();
        private readonly List<ArchipelagoItem> inventory = new List<ArchipelagoItem>();
        private readonly string clientUuid = Guid.NewGuid().ToString();
        private CancellationTokenSource cancellation;
        private ConcurrentQueue<string> outgoing;
        private SemaphoreSlim outgoingSignal;
        private Uri address;
        private string player;
        private string password;
        private string boundSeed;
        private int boundTeam;
        private int boundSlot;
        private PendingChecksSnapshot restored;
        private bool wantsConnection;
        private bool syncedItems;
        private int generation;
        private int attempts;
        private DateTime reconnectAt;
        private DateTime handshakeDeadline;
        private bool transportRunning;
        private bool disposed;
        private bool awaitingDataPackage;
        private const int MaxConnectionAttempts = 3;

        public ArchipelagoClient()
        {
            State = ConnectionState.Disconnected;
            Status = "not plugged in";
            SlotData = new JObject();
        }

        // address accepts hostname:port, ws://hostname:port or wss://hostname:port. Password is RAM-only.
        // restore may be null. Its identity must match the server before any restored checks are sent.
        public void Connect(string serverAddress, string slotName, string roomPassword, PendingChecksSnapshot restore = null)
        {
            if (disposed) throw new ObjectDisposedException("ArchipelagoClient");
            Uri uri;
            var value = (serverAddress ?? "").Trim();
            if (!value.Contains("://")) value = DefaultScheme(value) + value;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri) ||
                (uri.Scheme != "ws" && uri.Scheme != "wss") || string.IsNullOrEmpty(uri.Host) ||
                uri.Port < 1 || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("Enter a valid ws:// or wss:// server address and port.", "serverAddress");
            if (string.IsNullOrWhiteSpace(slotName)) throw new ArgumentException("A slot name is required.", "slotName");
            StopTransport();
            address = uri;
            player = slotName.Trim();
            password = roomPassword ?? "";
            restored = restore == null ? null : new PendingChecksSnapshot {
                SeedName = restore.SeedName, Team = restore.Team, Slot = restore.Slot,
                Locations = restore.Locations == null ? new long[0] : (long[])restore.Locations.Clone()
            };
            boundSeed = null;
            SeedName = null;
            Team = Slot = 0;
            SlotData = new JObject();
            pendingLocations.Clear();
            checkedLocations.Clear();
            missingLocations.Clear();
            inventory.Clear();
            notifiedSends.Clear();
            playerNames.Clear();
            playerGames.Clear();
            itemNames.Clear();
            locationNames.Clear();
            syncedItems = false;
            attempts = 0;
            wantsConnection = true;
            StartTransport();
        }

        public void Disconnect()
        {
            wantsConnection = false;
            StopTransport();
            password = null;
            SetState(ConnectionState.Disconnected, "Disconnected");
        }

        // Resume only the previously authenticated connection; preserve seed, slot,
        // inventory and durable checks so a different room cannot receive them.
        public void Resume(string serverAddress, string slotName, string roomPassword)
        {
            if (disposed) throw new ObjectDisposedException("ArchipelagoClient");
            Uri uri;
            string value = (serverAddress ?? "").Trim();
            if (!value.Contains("://")) value = DefaultScheme(value) + value;
            if (boundSeed == null || !Uri.TryCreate(value, UriKind.Absolute, out uri) ||
                (uri.Scheme != "ws" && uri.Scheme != "wss") || string.IsNullOrEmpty(uri.Host) ||
                uri.Port < 1 || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment) ||
                !string.Equals((slotName ?? "").Trim(), player, StringComparison.Ordinal))
                throw new InvalidOperationException("Enter a valid server address and the same slot, or restart to switch saves.");
            address = uri;
            password = roomPassword ?? "";
            attempts = 0;
            wantsConnection = true;
            StartTransport();
        }

        public void Dispose()
        {
            if (disposed) return;
            Disconnect();
            disposed = true;
        }

        // Use on the Unity thread once per frame. Network messages and every event are dispatched here.
        public void Update()
        {
            if (disposed) return;
            Action action;
            while (mainThread.TryDequeue(out action)) action();
            if (wantsConnection && transportRunning && !IsConnected && DateTime.UtcNow >= handshakeDeadline)
            {
                StopTransport();
                ConnectionLost("Connection timed out.");
            }
            if (wantsConnection && !transportRunning && State == ConnectionState.Reconnecting && DateTime.UtcNow >= reconnectAt)
                StartTransport();
        }

        // The host must persist this snapshot on PendingChecksChanged (and after a successful QueueLocation).
        // Returns null before the slot identity has been authenticated. It never contains credentials.
        public PendingChecksSnapshot ExportPendingChecks()
        {
            if (boundSeed == null) return null;
            return new PendingChecksSnapshot { SeedName = boundSeed, Team = boundTeam, Slot = boundSlot,
                Locations = pendingLocations.ToArray() };
        }

        // Queues a known missing location, including while reconnecting. Returns false if not authenticated,
        // unknown, checked, or already pending. The host must durably save before hiding the pickup.
        public bool QueueLocation(long locationId)
        {
            if (boundSeed == null || !missingLocations.Contains(locationId) || !pendingLocations.Add(locationId)) return false;
            try { if (PendingChecksChanged != null) PendingChecksChanged(); }
            catch { pendingLocations.Remove(locationId); throw; }
            if (IsConnected) SendLocations(new[] { locationId });
            return true;
        }

        // Restore only after the server has authenticated the slot identity. No checks are
        // transmitted here: HandleConnected sends them after all session setup succeeds.
        public void RestorePendingChecks(PendingChecksSnapshot snapshot)
        {
            if (snapshot == null) return;
            if (boundSeed == null || snapshot.SeedName != boundSeed || snapshot.Team != Team || snapshot.Slot != Slot)
                throw new InvalidDataException("Pending checks belong to a different multiworld slot.");
            foreach (long id in snapshot.Locations ?? new long[0])
                if (missingLocations.Contains(id)) pendingLocations.Add(id);
        }

        // The selected world must use the same IDs as the physical pickup mapping.
        public void ValidateGameData(IDictionary<string, long> expectedItems, IDictionary<string, long> expectedLocations)
        {
            Dictionary<long, string> actualItems, actualLocations;
            if (!itemNames.TryGetValue(GameName, out actualItems) || !locationNames.TryGetValue(GameName, out actualLocations))
                throw new InvalidDataException("Server game data is unavailable; cannot verify location compatibility.");
            foreach (var pair in expectedItems)
                if (!actualItems.ContainsKey(pair.Value) || actualItems[pair.Value] != pair.Key)
                    throw new InvalidDataException("Incompatible server item mapping: " + pair.Key);
            foreach (var pair in expectedLocations)
                if (!actualLocations.ContainsKey(pair.Value) || actualLocations[pair.Value] != pair.Key)
                    throw new InvalidDataException("Incompatible server location mapping: " + pair.Key);
        }

        public void SendGoal()
        {
            if (IsConnected) Send(new JObject { ["cmd"] = "StatusUpdate", ["status"] = 30 });
        }

        public string PlayerName(int slot)
        {
            if (slot == 0) return "Archipelago";
            string result;
            return playerNames.TryGetValue(slot, out result) ? result : "Player " + slot;
        }

        public string ItemName(long id, int ownerSlot)
        {
            return Lookup(itemNames, id, ownerSlot, "Item ");
        }

        public string LocationName(long id, int ownerSlot)
        {
            if (id == -1) return "Cheat Console";
            if (id == -2) return "Server";
            return Lookup(locationNames, id, ownerSlot, "Location ");
        }

        private string Lookup(Dictionary<string, Dictionary<long, string>> packages, long id, int slot, string fallback)
        {
            string game, result;
            Dictionary<long, string> package;
            if (playerGames.TryGetValue(slot, out game) && packages.TryGetValue(game, out package) && package.TryGetValue(id, out result)) return result;
            return fallback + id;
        }

        private void StartTransport()
        {
            StopTransport();
            if (!wantsConnection) return;
            int current = generation;
            cancellation = new CancellationTokenSource();
            outgoing = new ConcurrentQueue<string>();
            outgoingSignal = new SemaphoreSlim(0);
            var queue = outgoing;
            var signal = outgoingSignal;
            var token = cancellation.Token;
            var endpoint = address;
            awaitingDataPackage = false;
            transportRunning = true;
            handshakeDeadline = DateTime.UtcNow.AddSeconds(20);
            SetState(attempts == 0 ? ConnectionState.Connecting : ConnectionState.Reconnecting,
                attempts == 0 ? "Connecting…" : "Reconnecting…");
            Task.Run(() => RunTransport(endpoint, current, queue, signal, token));
        }

        private void StopTransport()
        {
            generation++;
            transportRunning = false;
            if (cancellation != null) { cancellation.Cancel(); cancellation = null; }
            outgoing = null;
            outgoingSignal = null;
        }

        private async Task RunTransport(Uri uri, int current, ConcurrentQueue<string> queue, SemaphoreSlim signal, CancellationToken token)
        {
            // Hosted rooms require TLS. For other plain endpoints, a failed HTTP
            // upgrade gets one secure attempt; a requested secure URL is never downgraded.
            var endpoints = uri.Scheme == "ws" ? new[] { uri, new UriBuilder(uri) { Scheme = "wss", Port = uri.Port }.Uri } : new[] { uri };
            foreach (var endpoint in endpoints)
            {
                bool opened = false;
                try
                {
                    using (var socket = new ClientWebSocket())
                    using (var linked = CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                        {
                            connectTimeout.CancelAfter(TimeSpan.FromSeconds(10));
                            await socket.ConnectAsync(endpoint, connectTimeout.Token).ConfigureAwait(false);
                        }
                        opened = true;
                        // Cache the working scheme so reconnects do not repeat a failed plain handshake.
                        Post(current, () => { address = endpoint; handshakeDeadline = DateTime.UtcNow.AddSeconds(20); });
                        Task writer = WriteLoop(socket, queue, signal, linked.Token);
                        var abortOnWriteFailure = writer.ContinueWith(t => { if (t.IsFaulted) socket.Abort(); }, TaskScheduler.Default);
                        try { await ReadLoop(socket, current, linked.Token).ConfigureAwait(false); }
                        finally { linked.Cancel(); try { await writer.ConfigureAwait(false); } catch (OperationCanceledException) { } }
                    }
                    if (!token.IsCancellationRequested) Post(current, () => ConnectionLost("Server closed the connection."));
                    return;
                }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested) return;
                    if (!opened && endpoint.Scheme == "ws")
                    {
                        Post(current, () => {
                            handshakeDeadline = DateTime.UtcNow.AddSeconds(20);
                            SetState(attempts == 0 ? ConnectionState.Connecting : ConnectionState.Reconnecting,
                                "Trying a secure connection (wss)…");
                        });
                        continue;
                    }
                    Post(current, () => ConnectionLost("Connection failed (" + endpoint.Scheme + "): " + ex.GetBaseException().Message));
                    return;
                }
            }
            // signal remains valid until the main thread consumes the disconnect notification;
            // otherwise a pickup arriving in that interval can race with disposal.
        }

        private static string DefaultScheme(string value)
        {
            Uri candidate;
            if (Uri.TryCreate("ws://" + value, UriKind.Absolute, out candidate) &&
                (candidate.Host.Equals("archipelago.gg", StringComparison.OrdinalIgnoreCase) ||
                 candidate.Host.EndsWith(".archipelago.gg", StringComparison.OrdinalIgnoreCase))) return "wss://";
            return "ws://";
        }

        private static async Task WriteLoop(ClientWebSocket socket, ConcurrentQueue<string> queue, SemaphoreSlim signal, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                await signal.WaitAsync(token).ConfigureAwait(false);
                string message;
                while (queue.TryDequeue(out message))
                {
                    byte[] data = Encoding.UTF8.GetBytes(message);
                    await socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Text, true, token).ConfigureAwait(false);
                }
            }
        }

        private async Task ReadLoop(ClientWebSocket socket, int current, CancellationToken token)
        {
            var buffer = new byte[8192];
            while (!token.IsCancellationRequested)
            {
                using (var stream = new MemoryStream())
                {
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                        if (result.MessageType == WebSocketMessageType.Close) return;
                        if (result.MessageType != WebSocketMessageType.Text) throw new InvalidDataException("Unexpected binary WebSocket message.");
                        stream.Write(buffer, 0, result.Count);
                        if (stream.Length > 16 * 1024 * 1024) throw new InvalidDataException("Server message exceeds 16 MiB.");
                    } while (!result.EndOfMessage);
                    string message = Encoding.UTF8.GetString(stream.ToArray());
                    Post(current, () => HandleMessage(message));
                }
            }
        }

        private void Post(int current, Action action)
        {
            mainThread.Enqueue(() => { if (current == generation && !disposed) action(); });
        }

        private void Send(JObject command)
        {
            if (outgoing == null || outgoingSignal == null) return;
            outgoing.Enqueue(new JArray(command).ToString(Formatting.None));
            outgoingSignal.Release();
        }

        private void SendLocations(IEnumerable<long> locations)
        {
            var list = locations.ToArray();
            if (list.Length != 0) Send(new JObject { ["cmd"] = "LocationChecks", ["locations"] = new JArray(list) });
        }

        private void ConnectionLost(string message)
        {
            if (!wantsConnection) return;
            StopTransport();
            transportRunning = false;
            attempts++;
            if (attempts >= MaxConnectionAttempts)
            {
                FailConnection(message + " Stopped after " + MaxConnectionAttempts + " attempts; check the address and press Connect to retry.");
                return;
            }
            reconnectAt = DateTime.UtcNow.AddSeconds(Math.Min(30, Math.Pow(2, Math.Min(attempts - 1, 5))));
            SetState(ConnectionState.Reconnecting, message + " Retrying (" + (attempts + 1) + "/" + MaxConnectionAttempts + ")…");
        }

        public void FailConnection(string message)
        {
            wantsConnection = false;
            StopTransport();
            password = null;
            SetState(ConnectionState.Error, message);
        }

        private void SetState(ConnectionState state, string status)
        {
            State = state;
            Status = status;
            if (StateChanged != null) StateChanged(state, status);
        }

        private void HandleMessage(string json)
        {
            try
            {
                var packets = JArray.Parse(json);
                bool connectedInBatch = false;
                foreach (JToken raw in packets)
                {
                    var packet = raw as JObject;
                    if (packet == null) continue;
                    switch ((string)packet["cmd"])
                    {
                        case "RoomInfo": HandleRoomInfo(packet); break;
                        case "DataPackage": HandleDataPackage(packet); break;
                        case "Connected": HandleConnected(packet); connectedInBatch = IsConnected; break;
                        case "ConnectionRefused":
                            wantsConnection = false;
                            StopTransport();
                            password = null;
                            SetState(ConnectionState.Error, "Connection refused: " + string.Join(", ", ((JArray)packet["errors"] ?? new JArray()).Select(x => (string)x).ToArray()));
                            break;
                        case "RoomUpdate": HandleRoomUpdate(packet); break;
                        case "ReceivedItems": HandleItems(packet); break;
                        case "PrintJSON": HandlePrint(packet); break;
                        case "InvalidPacket": ReportError("Server rejected " + (string)packet["original_cmd"] + ": " + (string)packet["text"]); break;
                    }
                    if (!wantsConnection) break;
                }
                // The standard server sends initial inventory in the same message as Connected;
                // it sends no ReceivedItems packet when the initial inventory is empty.
                if (connectedInBatch && IsConnected)
                {
                    syncedItems = true;
                    // Stock Archipelago sends the initial inventory in the same batch as
                    // Connected. Attach only after every packet in that batch was applied.
                    if (SessionConnected != null) SessionConnected();
                    if (IsConnected) SendLocations(pendingLocations.Where(id => missingLocations.Contains(id)));
                }
            }
            catch (Exception ex)
            {
                ReportError("Invalid server packet: " + ex.Message);
                if (wantsConnection) FailConnection("Could not process server data: " + ex.Message);
            }
        }

        private void HandleRoomInfo(JObject packet)
        {
            var seed = (string)packet["seed_name"];
            if (string.IsNullOrEmpty(seed)) throw new InvalidDataException("Server did not provide a seed name.");
            if (boundSeed != null && seed != boundSeed)
            {
                wantsConnection = false;
                StopTransport();
                password = null;
                SetState(ConnectionState.Error, "Server seed changed; refusing to send saved checks.");
                return;
            }
            SeedName = seed;
            var games = packet["games"] as JArray ?? new JArray(GameName);
            awaitingDataPackage = true;
            Send(new JObject { ["cmd"] = "GetDataPackage", ["games"] = games.DeepClone() });
        }

        private void SendConnect()
        {
            awaitingDataPackage = false;
            Send(new JObject {
                ["cmd"] = "Connect", ["game"] = GameName, ["name"] = player,
                ["password"] = password, ["uuid"] = clientUuid,
                ["version"] = new JObject { ["class"] = "Version", ["major"] = 0, ["minor"] = 6, ["build"] = 0 },
                ["items_handling"] = 7, ["tags"] = new JArray(), ["slot_data"] = true
            });
        }

        private void HandlePrint(JObject packet)
        {
            if ((string)packet["type"] != "ItemSend" || !(packet["item"] is JObject raw)) return;
            int source = (int?)raw["player"] ?? 0, receiver = (int?)packet["receiving"] ?? 0;
            long location = (long?)raw["location"] ?? 0, item = (long?)raw["item"] ?? 0;
            if (source != Slot || receiver == Slot || !notifiedSends.Add(location)) return;
            if (ItemSent != null) ItemSent(new ArchipelagoItem {
                ItemId = item, LocationId = location, SourceSlot = source,
                Flags = (int?)raw["flags"] ?? 0, ItemName = ItemName(item, receiver),
                LocationName = LocationName(location, source), SourcePlayer = PlayerName(source)
            }, PlayerName(receiver));
        }

        private void HandleConnected(JObject packet)
        {
            int team = (int)packet["team"], slot = (int)packet["slot"];
            if (boundSeed != null && (boundTeam != team || boundSlot != slot))
            {
                wantsConnection = false;
                StopTransport();
                password = null;
                SetState(ConnectionState.Error, "Server slot changed; refusing to send saved checks.");
                return;
            }
            boundSeed = SeedName; boundTeam = Team = team; boundSlot = Slot = slot;
            SlotData = packet["slot_data"] as JObject ?? new JObject();
            UpdatePlayers(packet);
            UpdateSlotInfo(packet);
            checkedLocations.Clear(); missingLocations.Clear();
            foreach (JToken loc in (JArray)packet["checked_locations"] ?? new JArray()) checkedLocations.Add((long)loc);
            foreach (JToken loc in (JArray)packet["missing_locations"] ?? new JArray()) missingLocations.Add((long)loc);
            if (restored != null)
            {
                if (restored.SeedName == boundSeed && restored.Team == Team && restored.Slot == Slot)
                {
                    foreach (long id in restored.Locations ?? new long[0])
                        if (missingLocations.Contains(id)) pendingLocations.Add(id);
                }
                else if ((restored.Locations ?? new long[0]).Length != 0)
                    ReportError("Saved pending checks belong to another seed or slot and were not sent.");
                restored = null;
            }
            bool changed = pendingLocations.RemoveWhere(id => checkedLocations.Contains(id)) != 0;
            if (changed && PendingChecksChanged != null) PendingChecksChanged();
            attempts = 0;
            SetState(ConnectionState.Connected, "Connected as " + PlayerName(Slot));
            if (LocationsChanged != null) LocationsChanged();
        }

        private void HandleRoomUpdate(JObject packet)
        {
            UpdatePlayers(packet);
            UpdateSlotInfo(packet);
            var locations = packet["checked_locations"] as JArray;
            if (locations == null) return;
            bool changed = false, pendingChanged = false;
            foreach (JToken loc in locations)
            {
                long id = (long)loc;
                changed |= checkedLocations.Add(id);
                missingLocations.Remove(id);
                if (pendingLocations.Remove(id))
                {
                    pendingChanged = true;
                    if (LocationAcknowledged != null) LocationAcknowledged(id, LocationName(id, Slot));
                }
            }
            if (pendingChanged && PendingChecksChanged != null) PendingChecksChanged();
            if (changed && LocationsChanged != null) LocationsChanged();
        }

        private void UpdatePlayers(JObject packet)
        {
            var players = packet["players"] as JArray;
            if (players == null) return;
            foreach (JObject entry in players.OfType<JObject>())
                if ((int?)entry["team"] == Team) playerNames[(int)entry["slot"]] = (string)entry["alias"] ?? (string)entry["name"];
        }

        private void UpdateSlotInfo(JObject packet)
        {
            var slots = packet["slot_info"] as JObject;
            if (slots == null) return;
            int players = 0;
            foreach (var property in slots.Properties())
            {
                int id;
                if (int.TryParse(property.Name, out id) && property.Value["game"] != null)
                    playerGames[id] = (string)property.Value["game"];
                var kind = property.Value["type"];
                if (kind != null && kind.Type == JTokenType.Integer && (int)kind == 1) players++;
            }
            if (players > PlayerSlots) PlayerSlots = players;
        }

        private void HandleDataPackage(JObject packet)
        {
            var games = packet.SelectToken("data.games") as JObject;
            if (games == null) return;
            foreach (var game in games.Properties())
            {
                var items = game.Value["item_name_to_id"] as JObject;
                var locations = game.Value["location_name_to_id"] as JObject;
                if (items != null) itemNames[game.Name] = Invert(items);
                if (locations != null) locationNames[game.Name] = Invert(locations);
            }
            if (awaitingDataPackage && itemNames.ContainsKey(GameName) && locationNames.ContainsKey(GameName)) SendConnect();
        }

        private static Dictionary<long, string> Invert(JObject names)
        {
            var result = new Dictionary<long, string>();
            foreach (var pair in names.Properties()) result[(long)pair.Value] = pair.Name;
            return result;
        }

        private void HandleItems(JObject packet)
        {
            int index = (int)packet["index"];
            if (index < 0) throw new InvalidDataException("Negative item index.");
            var items = packet["items"] as JArray ?? new JArray();
            if (index == 0)
            {
                var previous = inventory.ToArray();
                inventory.Clear();
                int i = 0;
                foreach (JObject raw in items.OfType<JObject>()) inventory.Add(ParseItem(raw, i++));
                bool wasSynced = syncedItems;
                syncedItems = true;
                if (InventoryChanged != null) InventoryChanged();
                // A full sync replaces inventory; only genuinely new tail entries are notifications.
                if (wasSynced && inventory.Count > previous.Length && PrefixMatches(previous, inventory))
                    for (int n = previous.Length; n < inventory.Count; n++) if (ItemReceived != null) ItemReceived(inventory[n]);
                return;
            }
            if (index > inventory.Count)
            {
                Send(new JObject { ["cmd"] = "Sync" });
                SendLocations(pendingLocations);
                return;
            }
            int position = index;
            foreach (JObject raw in items.OfType<JObject>())
            {
                var item = ParseItem(raw, position++);
                if (item.Index < inventory.Count)
                {
                    if (!SameItem(inventory[item.Index], item))
                    {
                        Send(new JObject { ["cmd"] = "Sync" });
                        SendLocations(pendingLocations);
                        return;
                    }
                    continue;
                }
                inventory.Add(item);
                if (InventoryChanged != null) InventoryChanged();
                if (syncedItems && ItemReceived != null) ItemReceived(item);
            }
        }

        private ArchipelagoItem ParseItem(JObject raw, int index)
        {
            long item = (long)raw["item"], location = (long)raw["location"];
            int source = (int)raw["player"];
            return new ArchipelagoItem { Index = index, ItemId = item, LocationId = location, SourceSlot = source,
                Flags = (int?)raw["flags"] ?? 0, ItemName = ItemName(item, Slot),
                LocationName = LocationName(location, source), SourcePlayer = PlayerName(source) };
        }

        private static bool SameItem(ArchipelagoItem a, ArchipelagoItem b)
        {
            return a.ItemId == b.ItemId && a.LocationId == b.LocationId && a.SourceSlot == b.SourceSlot && a.Flags == b.Flags;
        }
        private static bool PrefixMatches(ArchipelagoItem[] previous, List<ArchipelagoItem> current)
        {
            for (int i = 0; i < previous.Length; i++) if (!SameItem(previous[i], current[i])) return false;
            return true;
        }
        private void ReportError(string message) { if (Error != null) Error(message); }
    }
}
