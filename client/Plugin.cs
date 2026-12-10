using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConbunnArchipelago
{
    // Keep the original plugin GUID so BepInEx cannot activate two incompatible
    // clients in one process. Replace the existing client when switching versions.
    [BepInPlugin("org.conbunn.archipelago", "Conbunn Archipelago (Snail Version)", "0.5.1")]
    public sealed class Plugin : BaseUnityPlugin
    {
        private ArchipelagoClient client;
        private ConnectionUI panel;
        private Dictionary<string, string> collectibleMap, transitionMap, doorMap;
        private Dictionary<string, long> locations, items;
        private ConfigEntry<string> rememberedAddress;
        private ConfigEntry<string> rememberedSlot;
        private ConfigEntry<string> rememberedPassword;
        private string pendingPath;
        private bool initialized;

        private void Awake()
        {
            try
            {
                string data = Path.Combine(Path.GetDirectoryName(Info.Location), "Data");
                collectibleMap = ReadMap(Path.Combine(data, "LocationIds.txt"), ':', "");
                transitionMap = ReadMap(Path.Combine(data, "TransitionIds.txt"), ':', "Transition Unlock: ");
                doorMap = ReadMap(Path.Combine(data, "LocationDoors.txt"), ',', "").ToDictionary(p => "Transition Unlock: " + p.Key, p => p.Value);
                var world = JObject.Parse(File.ReadAllText(Path.Combine(data, "world-data.json")));
                locations = new Dictionary<string, long>();
                long id = 1;
                foreach (string type in new[] { "npcs", "coins", "cds", "skins" })
                    foreach (JArray row in (JArray)world[type]) locations.Add((string)row[0], id++);
                foreach (string region in world["regions"].Values<string>()) locations.Add("Visit: " + region, id++);
                items = new Dictionary<string, long>(); id = 1;
                foreach (string type in new[] { "unlocks", "abilities" })
                    foreach (JToken item in (JArray)world[type]) items.Add((string)item, id++);
                items.Add("CD", id++);
                foreach (string type in new[] { "fillers", "traps" })
                    foreach (string name in world[type].Values<string>()) items.Add(name, id++);
                foreach (string name in collectibleMap.Values)
                    if (!locations.ContainsKey(name)) throw new InvalidDataException("Unknown mapped location: " + name);
                client = new ArchipelagoClient();
                panel = gameObject.AddComponent<ConnectionUI>();
                ContentRuntime.Initialize(client, world, locations, panel);
                var feedMode = Config.Bind("Display", "TextFeed", false, "Use a compact text feed instead of toast cards. Toggle with F7.");
                panel.UseTextFeed = feedMode.Value;
                panel.FeedModeChanged = value => { feedMode.Value = value; Config.Save(); };
                rememberedAddress = Config.Bind("Connection", "Address", "archipelago.gg:38281",
                    "Last server address entered on the connect screen.");
                rememberedSlot = Config.Bind("Connection", "Slot", "",
                    "Last slot name entered on the connect screen.");
                rememberedPassword = Config.Bind("Connection", "Password", "",
                    "Last password entered on the connect screen. Stored locally in plain text.");
                panel.Address = rememberedAddress.Value;
                panel.Slot = rememberedSlot.Value;
                panel.Password = rememberedPassword.Value;
                panel.ShowPanel = SceneManager.GetActiveScene().name == "ConbunnTitle";
                panel.ConnectRequested = Connect;
                panel.DisconnectRequested = Disconnect;
                GameHooks.TitleInputBlocked = () => panel != null && (panel.ShowPanel || panel.ShowChecks || panel.ShowTravel || panel.Connecting);
                GameHooks.GameplayInputBlocked = () => panel != null && (panel.ShowPanel || panel.ShowChecks || panel.ShowTravel);
                client.StateChanged += StateChanged;
                client.SessionConnected += Connected;
                client.PendingChecksChanged += PersistPending;
                client.LocationsChanged += GameHooks.Reconcile;
                client.InventoryChanged += GameHooks.RefreshProgression;
                client.ItemReceived += panel.ReceiveItem;
                client.ItemSent += panel.SentItem;
                client.LocationAcknowledged += (id, name) => panel.CheckPicked(id, name);
                client.Error += Error;
                SceneManager.sceneLoaded += SceneLoaded;
                new Harmony("org.conbunn.archipelago").PatchAll(typeof(GameHooks).Assembly);
                initialized = true;
                Logger.LogInfo("Conbunn Archipelago (Snail Version) ready. F8 opens the panel.");
            }
            catch (Exception ex) { Logger.LogError("Archipelago could not start: " + ex); }
        }

        private static Dictionary<string, string> ReadMap(string path, char separator, string prefix)
        {
            var result = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(path))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                int i = line.IndexOf(separator);
                if (i <= 0 || i == line.Length - 1) throw new InvalidDataException("Invalid mapping in " + path);
                result.Add(line.Substring(0, i), prefix + line.Substring(i + 1).Trim());
            }
            return result;
        }

        private void Connect(string address, string slot, string password)
        {
            // Remember the last attempt locally so a restart does not require retyping.
            rememberedAddress.Value = address;
            rememberedSlot.Value = slot;
            rememberedPassword.Value = password;
            Config.Save();

            if (GameHooks.AttachmentFailed)
            {
                panel.Status = "The AP save did not initialize. Restart the game before trying again.";
                return;
            }
            if (GameHooks.Active)
            {
                try { client.Resume(address, slot, password); }
                catch (Exception ex) { panel.Status = ex.Message; }
                return;
            }
            if (SceneManager.GetActiveScene().name != "ConbunnTitle")
            {
                panel.Status = "Return to the title screen before connecting.";
                return;
            }
            try { client.Connect(address, slot, password); }
            catch (Exception ex) { panel.Status = ex.Message; }
        }

        private void Disconnect()
        {
            client.Disconnect();
            panel.Password = "";
            panel.Status = GameHooks.Active ? "Disconnected. Reconnect with the same slot, or restart for vanilla." : "Disconnected.";
        }

        private void StateChanged(ArchipelagoClient.ConnectionState state, string status)
        {
            Logger.LogInfo("Archipelago " + state + ": " + status);
            panel.Connected = state == ArchipelagoClient.ConnectionState.Connected;
            panel.Connecting = state == ArchipelagoClient.ConnectionState.Connecting || state == ArchipelagoClient.ConnectionState.Reconnecting;
            panel.Status = status;
            if (state == ArchipelagoClient.ConnectionState.Reconnecting) panel.Toast("Connection lost", "Reconnecting. Queued checks will be sent when the connection returns.");
        }

        private void Connected()
        {
            try
            {
                if (GameHooks.AttachmentFailed) throw new InvalidOperationException("The AP save failed to initialize; restart the game.");
                if (GameHooks.Active) { GameHooks.ResendGoal(); GameHooks.Reconcile(); return; }
                client.ValidateGameData(items, locations);
                int contentVersion = (int?)client.SlotData["content_version"] ?? 0;
                if (contentVersion != 5 && contentVersion != 6)
                    throw new InvalidDataException("This client needs a v0.5.0 or newer Snail seed and matching game data.");
                // Only pair check→item when there's a single player; in a real multiworld the
                // item at your check belongs to someone else, so separate cards are honest.
                panel.PairChecks = client.PlayerSlots <= 1;
                int goal = (int?)client.SlotData["cds_required_to_goal"] ?? 0;
                if (goal < 5 || goal > 40) throw new InvalidDataException("The server did not supply a valid CD goal.");
                pendingPath = Path.Combine(Paths.ConfigPath, "ConbunnArchipelagoSnail", IdentityHash(client.SeedName, client.Team, client.Slot) + ".json");
                if (File.Exists(pendingPath))
                    client.RestorePendingChecks(JsonConvert.DeserializeObject<PendingChecksSnapshot>(File.ReadAllText(pendingPath)) ?? throw new InvalidDataException("Pending checks file is empty."));
                GameHooks.AttachAtTitle(new GameSessionHooks {
                    SeedName = client.SeedName, Team = client.Team, Slot = client.Slot, CdsRequired = goal,
                    CollectibleLocations = collectibleMap, TransitionItems = transitionMap, DoorObjects = doorMap,
                    HasItem = HasItem, CountItem = CountItem, LocationDone = LocationDone,
                    RecordLocation = RecordLocation, SendGoal = client.SendGoal, Error = Error,
                    BlockedTransition = panel.ShowBlocked
                });
                panel.ShowPanel = false;
                panel.Toast("Connected", "Archipelago session ready.");
                GameHooks.ResendGoal();
            }
            catch (Exception ex)
            {
                Logger.LogError("Could not prepare AP session: " + ex);
                string message = "Could not prepare AP session: " + ex.Message;
                if (GameHooks.AttachmentFailed) message += " Restart the game before retrying.";
                client.FailConnection(message);
                panel.ShowPanel = true;
                panel.Status = message;
            }
        }

        private static string IdentityHash(string seed, int team, int slot)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(seed + "\n" + team + "\n" + slot))).Replace("-", "").ToLowerInvariant();
        }
        private bool HasItem(string name) { return CountItem(name) > 0; }
        private int CountItem(string name)
        {
            long id;
            return (items.TryGetValue(name, out id) ? client.Inventory.Count(item => item.ItemId == id) : 0) +
                (name == "CD" ? ContentRuntime.LocalCDCount : 0);
        }
        private bool LocationDone(string name)
        {
            long id;
            return locations.TryGetValue(name, out id) && (client.CheckedLocations.Contains(id) || client.PendingLocations.Contains(id));
        }
        private bool RecordLocation(string name)
        {
            long id;
            if (!locations.TryGetValue(name, out id)) return false;
            if (LocationDone(name)) return true;
            if (!client.QueueLocation(id)) return false;
            return true;
        }
        private void PersistPending()
        {
            var snapshot = client.ExportPendingChecks();
            if (snapshot == null || pendingPath == null) throw new InvalidOperationException("The AP save is not ready.");
            Directory.CreateDirectory(Path.GetDirectoryName(pendingPath));
            string temp = pendingPath + ".tmp";
            byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(snapshot));
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (File.Exists(pendingPath)) File.Replace(temp, pendingPath, null);
            else File.Move(temp, pendingPath);
        }
        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "ConbunnTitle" && !GameHooks.Active && panel != null) panel.ShowPanel = true;
            if (GameHooks.Active && scene.name == "ConbunnGame") StartCoroutine(AfterSceneLoaded());
        }
        private IEnumerator AfterSceneLoaded()
        {
            yield return null;
            GameHooks.Reconcile();
            yield return new WaitForSecondsRealtime(1f);
            GameHooks.Reconcile();
        }
        private void Error(string message) { Logger.LogError(message); if (panel != null) panel.Toast("Archipelago error", message); }
        private void Update() { if (initialized) { client.Update(); ContentRuntime.Update(); } }
        private void OnDestroy()
        {
            GameHooks.TitleInputBlocked = null;
            GameHooks.GameplayInputBlocked = null;
            SceneManager.sceneLoaded -= SceneLoaded;
            if (client != null) client.Dispose();
        }
    }
}
