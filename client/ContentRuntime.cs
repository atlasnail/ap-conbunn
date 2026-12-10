using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ConbunnArchipelago
{
    public sealed class CheckEntry
    {
        public string Name, Region, State;
    }

    // Uses the same tables as the generator. All state and game calls stay on Unity's thread.
    public static class ContentRuntime
    {
        private static ArchipelagoClient client;
        private static JObject world;
        private static IDictionary<string, long> locations;
        private static ConnectionUI panel;
        private static readonly Queue<string> traps = new Queue<string>();
        private static int lastItem = -1;
        private static bool attached, readingAxis, swap;
        private static int signX, signY;
        private static string activeTrap;
        private static float remaining, pollAt, cooldown;
        private static string region;
        private static readonly HashSet<string> travelRegions = new HashSet<string>();
        public static bool CanTravel
        {
            get
            {
                if (!InGame || Time.timeScale <= 0) return false;
                var dialogue = Object.FindObjectOfType<PlayerDialogue>();
                var menu = Object.FindObjectOfType<PauseMenu>();
                var cd = Object.FindObjectOfType<CDConseguido>();
                return dialogue != null && !dialogue.estaHablando && !dialogue.estaTransition &&
                    (menu == null || !menu.estaPausa) && (cd == null || !cd.estaCDGet) &&
                    (SaveFileTrigger.Instance == null || !SaveFileTrigger.Instance.isSaving);
            }
        }
        public static string CurrentRegion { get { return region ?? "Unknown"; } }
        public static string TrapStatus { get { return remaining > 0 ? activeTrap + "  " + Mathf.CeilToInt(remaining) + "s" : ""; } }
        public static bool CDChecks { get { return Option("cd_checks", true); } }
        public static bool CostumeChecks { get { return Option("costume_checks", true); } }
        public static bool BidirectionalGates { get { return (int?)client.SlotData["logic_version"] >= 2; } }
        public static string MissingGate(string trigger) { return WorldLogic.MissingGate(world, trigger, item => Count(item) > 0); }
        private static bool Option(string name, bool fallback = false)
        { return client == null || client.SlotData[name] == null ? fallback : (int)client.SlotData[name] != 0; }
        private static bool InGame { get { return GameHooks.Active && SceneManager.GetActiveScene().name == "ConbunnGame"; } }
        private static int FileIndex { get { return SaveLoadManager.Instance == null ? 0 : SaveLoadManager.Instance.saveFileID; } }
        private static bool Playable
        {
            get
            {
                return CanTravel && !panel.ShowPanel && !panel.ShowChecks && !panel.ShowTravel;
            }
        }

        public static void Initialize(ArchipelagoClient ap, JObject data, IDictionary<string, long> ids, ConnectionUI ui)
        { client = ap; world = data; locations = ids; panel = ui; }

        public static int LocalCDCount
        {
            get
            {
                if (!GameHooks.Active || CDChecks || SaveLoadManager.Instance == null) return 0;
                var m = SaveLoadManager.Instance;
                var list = FileIndex == 0 ? m.cDsCollected0 : FileIndex == 1 ? m.cDsCollected1 : m.cDsCollected2;
                return list == null ? 0 : list.Where(x => x != null).Distinct().Count();
            }
        }

        private static int Count(string name)
        {
            if (name == "Real Coin") return PhysicalCoins();
            long id;
            // IDs follow the stable item table: progression first, then CDs and filler.
            var names = world["unlocks"].Values<string>().Concat(world["abilities"].Values<string>()).Concat(new[] { "CD" }).ToArray();
            id = Array.IndexOf(names, name) + 1;
            return (id > 0 ? client.Inventory.Count(x => x.ItemId == id) : 0) + (name == "CD" ? LocalCDCount : 0);
        }

        private static int PhysicalCoins()
        {
            var done = new HashSet<long>(client.CheckedLocations.Concat(client.PendingLocations));
            return world["coins"].OfType<JArray>().Count(row => done.Contains(locations[(string)row[0]]));
        }

        public static HashSet<string> ReachableRegions()
        {
            string start = (string)client.SlotData["resolved_start_region"] ?? "Cutout Forest";
            // A one-way drop changes what is reachable now. Do not keep using the
            // original spawn as if the player could still return there without pads.
            if (InGame && region != null) start = region;
            var reached = WorldLogic.Reachable(world, start, item => Count(item) > 0, BidirectionalGates);
            // Learned loading zones provide real return routes even when a cliff
            // cannot be climbed yet. New areas still obey their gates/abilities.
            if (InGame)
                foreach (string learned in travelRegions)
                    reached.UnionWith(WorldLogic.Reachable(world, learned, item => Count(item) > 0, BidirectionalGates));
            return reached;
        }

        public static string[] TravelRegions() { return travelRegions.OrderBy(x => x, StringComparer.Ordinal).ToArray(); }

        private static void LearnTravelRegion(string area)
        {
            if (area == null || !world["regions"].Values<string>().Contains(area) || travelRegions.Contains(area)) return;
            var learned = travelRegions.Concat(new[] { area }).ToArray();
            ES3.Save("AP_fast_travel_regions", learned);
            travelRegions.Add(area);
        }

        public static CheckEntry[] Checks()
        {
            if (client == null || !client.HasSession) return new CheckEntry[0];
            var reached = ReachableRegions();
            var checkedIds = new HashSet<long>(client.CheckedLocations);
            var pending = new HashSet<long>(client.PendingLocations);
            var missing = new HashSet<long>(client.MissingLocations);
            var rows = new List<JArray>();
            foreach (string kind in new[] { "npcs", "coins", "cds", "skins" })
                rows.AddRange(world[kind].OfType<JArray>());
            rows.AddRange(world["regions"].Values<string>().Select(r => new JArray("Visit: " + r, r)));
            return rows.Where(row => {
                long id = locations[(string)row[0]];
                return checkedIds.Contains(id) || pending.Contains(id) || missing.Contains(id);
            }).Select(row => {
                string name = (string)row[0];
                long id = locations[name];
                bool reachable = reached.Contains((string)row[1]) &&
                    WorldLogic.LocationRules(world, name, (string)row[1], BidirectionalGates).All(rule => Count((string)rule[1]) >= (int)rule[2]);
                return new CheckEntry { Name = name, Region = (string)row[1], State = checkedIds.Contains(id) ? "Done" :
                    pending.Contains(id) ? "Pending" : reachable ? "Available" : "Locked" };
            }).ToArray();
        }

        public static void Update()
        {
            if (!GameHooks.Active || GameHooks.AttachmentFailed) return;
            try
            {
                if (!attached)
                {
                    LoadTrapState();
                    travelRegions.Clear();
                    foreach (string area in ES3.Load("AP_fast_travel_regions", new string[0])) travelRegions.Add(area);
                    LearnTravelRegion((string)client.SlotData["resolved_start_region"] ?? "Cutout Forest");
                    // v0.5.0 had visit checks but no travel journal. Confirmed visits
                    // can restore known destinations without revealing any new area.
                    foreach (string area in world["regions"].Values<string>())
                    {
                        long visit;
                        if (locations.TryGetValue("Visit: " + area, out visit) && client.CheckedLocations.Contains(visit)) LearnTravelRegion(area);
                    }
                }
                var newItems = client.Inventory.Where(x => x.Index > lastItem).ToArray();
                if (newItems.Length > 0)
                {
                    var added = newItems.Where(x => TrapEnabled(x.ItemName)).Select(x => x.ItemName).ToArray();
                    // Persist the queue and cursor as one value so a crash cannot replay a trap.
                    var queue = traps.Concat(added).ToArray();
                    int next = newItems.Max(x => x.Index);
                    ES3.Save("AP_trap_state", new TrapSave { Index = next, Pending = queue });
                    foreach (string trap in added) traps.Enqueue(trap);
                    lastItem = next;
                }
                if (!InGame) { remaining = 0; activeTrap = null; return; }
                if (Time.realtimeSinceStartup >= pollAt)
                {
                    pollAt = Time.realtimeSinceStartup + .5f;
                    var m = SaveLoadManager.Instance;
                    string key = m.ubicationNameFinal[FileIndex];
                    region = (string)world["region_keys"][key] ?? region;
                    if (Playable && region != null) LearnTravelRegion(region);
                    if (Playable && Option("visit_checks") && region != null) RecordVisit(region);
                }
                if (!Playable) return;
                if (remaining > 0)
                {
                    remaining = Mathf.Max(0, remaining - Time.unscaledDeltaTime);
                    return;
                }
                cooldown = Mathf.Max(0, cooldown - Time.unscaledDeltaTime);
                if (cooldown > 0 || traps.Count == 0) return;
                string nextTrap = traps.Peek();
                if (nextTrap == "Teleport Trap" && !Teleport()) return;
                ES3.Save("AP_trap_state", new TrapSave { Index = lastItem, Pending = traps.Skip(1).ToArray() });
                traps.Dequeue();
                activeTrap = nextTrap;
                if (nextTrap == "Movement Trap")
                {
                    // A signed permutation preserves diagonals and analog stick magnitude.
                    // Always exchange axes, with independently randomized signs.
                    swap = true;
                    signX = UnityEngine.Random.value < .5f ? -1 : 1;
                    signY = UnityEngine.Random.value < .5f ? -1 : 1;
                }
                remaining = nextTrap == "Teleport Trap" ? 0 : 10f;
                cooldown = 5f;
                panel.Toast(nextTrap, nextTrap == "Teleport Trap" ? "A surprise stop on the tour." : "10 seconds of musical mischief.");
            }
            catch (Exception ex)
            {
                // Leave effects neutral on failure; the persistent queue can be retried on restart.
                remaining = 0;
                pollAt = Time.realtimeSinceStartup + 5f;
                if (Time.realtimeSinceStartup >= errorAt) { errorAt = Time.realtimeSinceStartup + 10f; Debug.LogError("[Conbunn AP content] " + ex); }
            }
        }
        private static float errorAt;
        public sealed class TrapSave { public int Index; public string[] Pending; }

        public static void LoadTrapState()
        {
            traps.Clear();
            var saved = ES3.Load("AP_trap_state", new TrapSave { Index = -1, Pending = new string[0] });
            lastItem = saved.Index;
            foreach (string trap in saved.Pending ?? new string[0]) if (TrapEnabled(trap)) traps.Enqueue(trap);
            attached = true;
        }

        private static bool TrapEnabled(string name)
        {
            return Option("traps") && (name == "Movement Trap" ? Option("movement_trap", true) :
                name == "Teleport Trap" ? Option("teleport_trap", true) : name == "Sluggish Trap" && Option("sluggish_trap", true));
        }

        public static float RemapAxis(Rewired.Player player, string action, float value)
        {
            if (readingAxis || !InGame || remaining <= 0 || (action != "PlayerX" && action != "PlayerY")) return value;
            if (activeTrap != "Movement Trap") return value;
            try
            {
                readingAxis = true;
                float source = swap ? player.GetAxisRaw(action == "PlayerX" ? "PlayerY" : "PlayerX") : value;
                return source * (action == "PlayerX" ? signX : signY);
            }
            finally { readingAxis = false; }
        }

        [HarmonyPatch(typeof(PlayerMovement), "FixedUpdate")]
        private static class SlowMovement
        {
            private static void Prefix(PlayerMovement __instance, out float __state)
            {
                __state = __instance.movimientoVelocidad;
                if (GameHooks.Active && activeTrap == "Sluggish Trap" && remaining > 0) __instance.movimientoVelocidad *= .5f;
            }
            private static void Postfix(PlayerMovement __instance, float __state) { __instance.movimientoVelocidad = __state; }
        }

        private static void RecordVisit(string area)
        {
            long id;
            if (locations.TryGetValue("Visit: " + area, out id) && client.MissingLocations.Contains(id) && !client.PendingLocations.Contains(id))
                client.QueueLocation(id);
        }

        public static bool CosmeticCostume(int index)
        {
            return GameHooks.Active && (index == (int?)client.SlotData["starting_costume"] ||
                (Option("randomize_costume_on_transition") && SaveLoadManager.Instance != null && index == SaveLoadManager.Instance.skinIndex[FileIndex]));
        }

        private static void WearCostume(int index)
        {
            var menu = Object.FindObjectOfType<PauseMenu>();
            if (menu == null || index < 0 || index >= menu.skinArray.Length) return;
            SaveLoadManager.Instance.skinIndex[FileIndex] = index;
            GameHooks.SyncCostumeFlags(menu, true);
            menu.skinArray[index].skinUnlocked = true;
            menu.skinArray[index].ChangeSkinAnimator(menu.connieSpriteAnimator);
            menu.skinArray[index].ChangeSkin(menu.skinImage);
            if (menu.skinChangeIcon != null) menu.skinChangeIcon.SetActive(true);
        }

        private static TransitionTrigger FindStart(string name)
        {
            return Resources.FindObjectsOfTypeAll<TransitionTrigger>().FirstOrDefault(t => t != null &&
                t.gameObject.scene.name == "ConbunnGame" && t.name == name && !t.isRespawn && !string.IsNullOrEmpty(t.ubicationPreciseData));
        }

        public static bool FastTravel(string area)
        {
            if (!CanTravel || !travelRegions.Contains(area)) return false;
            string preferred = (string)world["start_triggers"][area];
            var stop = preferred == null ? null : FindStart(preferred);
            if (stop == null)
                stop = Resources.FindObjectsOfTypeAll<TransitionTrigger>().FirstOrDefault(t => t != null &&
                    t.gameObject.scene.name == "ConbunnGame" && !t.isRespawn && !string.IsNullOrEmpty(t.ubicationPreciseData) &&
                    (string)world["region_keys"][t.ubicationPreciseData] == area);
            if (stop == null) { panel.Toast("Travel unavailable", "No safe loading-zone arrival was found for " + area + "."); return false; }
            TravelTo(stop);
            return true;
        }

        // Let the game's own transition pipeline update camera, lighting, music and save position.
        private static bool Teleport()
        {
            var reachable = ReachableRegions();
            var candidates = new List<TransitionTrigger>();
            foreach (var trigger in Resources.FindObjectsOfTypeAll<TransitionTrigger>())
            {
                if (trigger == null || trigger.gameObject.scene.name != "ConbunnGame" || trigger.isRespawn || trigger.isException) continue;
                string area = (string)world["region_keys"][trigger.ubicationPreciseData];
                string unlock = "Transition Unlock: " + area;
                bool gated = world["unlocks"].Values<string>().Contains(unlock);
                if (area == null || !reachable.Contains(area) || (gated && Count(unlock) == 0)) continue;
                if (region != null && !WorldLogic.Reachable(world, area, item => Count(item) > 0, BidirectionalGates).Contains(region)) continue;
                var player = Object.FindObjectOfType<PlayerMovement>();
                if (player != null && Vector3.Distance(player.transform.position, new Vector3(trigger.positionX, trigger.positionY, trigger.positionZ)) < 5f) continue;
                // Duplicate trigger colliders share destinations; select each stop only once.
                if (!candidates.Any(t => t.positionX == trigger.positionX && t.positionY == trigger.positionY && t.positionZ == trigger.positionZ))
                    candidates.Add(trigger);
            }
            if (candidates.Count == 0) return false;
            var stop = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            TravelTo(stop);
            return true;
        }

        private static void TravelTo(TransitionTrigger stop)
        {
            var m = SaveLoadManager.Instance;
            m.conniePosX[FileIndex] = stop.positionX; m.conniePosY[FileIndex] = stop.positionY; m.conniePosZ[FileIndex] = stop.positionZ;
            m.lightingID[FileIndex] = stop.lightingID; m.pauseCursorID[FileIndex] = stop.pauseCursorID;
            m.ubicationSpecific[FileIndex] = stop.ubicationGlobal; m.ubicationNameFinal[FileIndex] = stop.ubicationPreciseData;
            var tc = TransitionController.Instance;
            var movement = Object.FindObjectOfType<PlayerMovement>();
            if (movement != null) movement.rb.velocity = Vector3.zero;
            Object.FindObjectOfType<PlayerDialogue>().estaHablando = true;
            Object.FindObjectOfType<PlayerDialogue>().estaTransition = true;
            tc.isRespawnCT = false; tc.isExceptionCT = stop.isException; tc.isExceptionIDCT = stop.isExceptionID;
            tc.changeMusicCT = true; tc.resetElementsCT = true;
            // Reset low gravity when leaving the special region without using its exit trigger.
            m.gravityID[FileIndex] = stop.isException && stop.isExceptionID == 4 ? 1 : 0;
            tc.saveInTransitions = true;
            tc.TransitionControllerEnterFile();
            // The native transition saver has a four-second cooldown. A quick F6
            // return must still resume at its destination if the game is closed now.
            ES3.Save("F_conniePosX", m.conniePosX); ES3.Save("F_conniePosY", m.conniePosY); ES3.Save("F_conniePosZ", m.conniePosZ);
            ES3.Save("F_lightingID", m.lightingID); ES3.Save("F_pauseCursorID", m.pauseCursorID);
            ES3.Save("F_ubicationPrecise", m.ubicationSpecific); ES3.Save("F_gravityID", m.gravityID);
            ES3.Save("G_ubicationNameFinal", m.ubicationNameFinal); ES3.Save("G_ubicationNameESP", m.ubicationNameESP); ES3.Save("G_ubicationNameENG", m.ubicationNameENG);
        }

        [HarmonyPatch(typeof(SaveLoadManager), "EnterFileActions")]
        private static class StartingPoint
        {
            private static void Prefix(SaveLoadManager __instance)
            {
                if (!GameHooks.Active) return;
                // Only initialize a new AP file once; reconnects and game restarts keep its checkpoint.
                string key = "AP_content_started_" + __instance.saveFileID;
                if (ES3.Load(key, false)) return;
                string area = (string)client.SlotData["resolved_start_region"];
                if ((int?)client.SlotData["starting_location"] != 0)
                {
                    var start = FindStart((string)world["start_triggers"][area]);
                    if (start == null) throw new InvalidOperationException("Could not find starting entrance: " + area);
                    int i = __instance.saveFileID;
                    __instance.conniePosX[i] = start.positionX; __instance.conniePosY[i] = start.positionY; __instance.conniePosZ[i] = start.positionZ;
                    __instance.lightingID[i] = start.lightingID; __instance.pauseCursorID[i] = start.pauseCursorID;
                    __instance.ubicationSpecific[i] = start.ubicationGlobal; __instance.ubicationNameFinal[i] = start.ubicationPreciseData;
                }
                int costume = (int?)client.SlotData["starting_costume"] ?? 0;
                if (costume > 0) __instance.skinIndex[__instance.saveFileID] = costume;
                // Save the checkpoint before its initialization marker.
                ES3.Save("F_conniePosX", __instance.conniePosX); ES3.Save("F_conniePosY", __instance.conniePosY); ES3.Save("F_conniePosZ", __instance.conniePosZ);
                ES3.Save("F_lightingID", __instance.lightingID); ES3.Save("F_pauseCursorID", __instance.pauseCursorID);
                ES3.Save("F_ubicationPrecise", __instance.ubicationSpecific); ES3.Save("G_ubicationNameFinal", __instance.ubicationNameFinal);
                ES3.Save("F_skinIndex", __instance.skinIndex);
                ES3.Save(key, true);
            }
            private static void Postfix() { if (GameHooks.Active) { GameHooks.RefreshProgression(); GameHooks.Reconcile(); } }
        }

        [HarmonyPatch(typeof(TransitionController), "FindTPType")]
        private static class Arrival
        {
            private static void Postfix()
            {
                if (!GameHooks.Active) return;
                string key = SaveLoadManager.Instance.ubicationNameFinal[FileIndex];
                region = (string)world["region_keys"][key] ?? region;
                if (region != null) LearnTravelRegion(region);
                if (Option("visit_checks") && region != null) RecordVisit(region);
                if (Option("randomize_costume_on_transition"))
                {
                    var menu = Object.FindObjectOfType<PauseMenu>();
                    if (menu != null && menu.skinArray.Length > 1)
                    {
                        int current = SaveLoadManager.Instance.skinIndex[FileIndex];
                        int next = UnityEngine.Random.Range(0, menu.skinArray.Length - 1);
                        WearCostume(next >= current ? next + 1 : next);
                    }
                }
                else if (Option("random_starting_costume")) WearCostume(SaveLoadManager.Instance.skinIndex[FileIndex]);
            }
        }
    }
}
