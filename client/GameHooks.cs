using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ConbunnArchipelago
{
    // All methods and delegates are called on Unity's main thread.
    // A session remains attached, including while the socket reconnects, until DetachAtTitle.
    public sealed class GameSessionHooks
    {
        public string SeedName;
        public int Team;
        public int Slot;
        public int CdsRequired;
        // Keys are "Coin_<scene>,/<hierarchy>" or "Cd_<scene>,/<hierarchy>".
        public IDictionary<string, string> CollectibleLocations;
        // Keys are TransitionTrigger object names; values are the complete AP item names.
        public IDictionary<string, string> TransitionItems;
        // Optional mapping of transition item name to scene-object path; each object's children
        // are displayed only when unlocked (the trigger remains active for later refreshes).
        public IDictionary<string, string> DoorObjects;
        public Func<string, bool> HasItem;
        public Func<string, int> CountItem;
        // Includes both server-acknowledged and locally durable pending checks.
        public Func<string, bool> LocationDone;
        // MUST synchronously persist a new pending check before returning true. Return true for
        // already-done checks; return false on missing/unknown mappings or persistence failure.
        public Func<string, bool> RecordLocation;
        public Action SendGoal;
        public Action<string> Error;
        // Called when a locked transition turns the player away; the argument is the missing AP item.
        public Action<string> BlockedTransition;
    }

    public static class GameHooks
    {
        private static GameSessionHooks session;
        private static string savePath;
        private static bool goalReached;
        private static bool attachmentFailed;
        private static bool recordingPickup;
        public static bool GoalReached { get { return goalReached; } }
        // The host calls this on reconnect; StatusUpdate is idempotent on the AP server.
        public static void ResendGoal() { if (Active && goalReached) session.SendGoal(); }
        private static readonly HashSet<string> reportedErrors = new HashSet<string>();
        private static readonly string[] SkinLocations = {
            "Skin from Ara #1", "Skin from Ara #2", "Conbunn Suit", "Space Suit", "Skin from Fuya"
        };
        private static readonly int[] SkinAreas = { 1, 1, 6, 7, 0 };
        private static readonly int[] SkinGlobals = { 1, 1, 5, 7, 0 };
        public static bool Active { get { return session != null; } }
        public static Func<bool> TitleInputBlocked;
        public static Func<bool> GameplayInputBlocked;
        public static bool AttachmentFailed { get { return attachmentFailed; } }
        public static string SavePath { get { return savePath; } }

        // Call Harmony.PatchAll(typeof(GameHooks).Assembly) once at plugin startup.
        // Only switch modes on the title screen. The session's AP path is distinct for every
        // seed/team/slot and is never based on server-supplied text as a path component.
        public static void AttachAtTitle(GameSessionHooks hooks)
        {
            if (SceneManager.GetActiveScene().name != "ConbunnTitle")
                throw new InvalidOperationException("Connect from the title screen before loading a save.");
            if (Active) throw new InvalidOperationException("an AP save is already running — restart the game before switching.");
            if (hooks == null || string.IsNullOrEmpty(hooks.SeedName) || hooks.Team < 0 || hooks.Slot <= 0 ||
                hooks.CdsRequired < 1 || hooks.CollectibleLocations == null || hooks.TransitionItems == null ||
                hooks.HasItem == null || hooks.CountItem == null || hooks.LocationDone == null ||
                hooks.RecordLocation == null || hooks.SendGoal == null)
                throw new ArgumentException("the session isn't fully set up yet.");

            string identity = ArchipelagoClient.GameName + "\n" + hooks.SeedName + "\n" + hooks.Team + "\n" + hooks.Slot;
            byte[] digest;
            using (var sha = SHA256.Create()) digest = sha.ComputeHash(Encoding.UTF8.GetBytes(identity));
            string hash = BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
            savePath = Path.Combine(Application.persistentDataPath, "ConbunnArchipelagoSnail_" + hash + ".es3");
            session = hooks;
            goalReached = false;
            reportedErrors.Clear();
            // Explicitly load defaults too: this replaces in-memory vanilla values for a new AP file.
            // On failure remain in AP mode, so subsequent writes cannot fall back to the vanilla save.
            try
            {
                ReloadTitleSave();
                goalReached = ES3.Load("AP_goal_reached", false);
            }
            catch
            {
                attachmentFailed = true;
                throw;
            }
        }

        // Only call on title after stopping AP gameplay. AP state never writes into the vanilla file.
        public static void DetachAtTitle()
        {
            if (!Active) return;
            if (SceneManager.GetActiveScene().name != "ConbunnTitle")
                throw new InvalidOperationException("get back to the title screen before leaving AP mode.");
            // Switching out is intentionally not supported in-process: title-scene objects may
            // retain AP data. Restart to restore vanilla safely.
            throw new InvalidOperationException("Restart the game to leave AP mode safely.");
        }

        private static void ReloadTitleSave()
        {
            var manager = SaveLoadManager.Instance;
            if (manager == null) throw new InvalidOperationException("the save manager isn't ready yet.");
            manager.LoadGlobal();
            manager.LoadOptions();
            manager.LoadFile();
            manager.LoadNested(true);
        }

        private static bool IsPlayer(Collider other) { return other != null && other.name == "Player"; }
        private static bool Has(string name) { return session.HasItem(name); }
        private static int Count(string name) { return Math.Max(0, session.CountItem(name)); }
        private static bool Done(string name) { return session.LocationDone(name); }
        private static void Report(string message)
        {
            if (!reportedErrors.Add(message)) return;
            if (session.Error != null) session.Error(message);
            else Debug.LogError("[Conbunn Archipelago] " + message);
        }
        private static string ObjectKey(Component component, string kind)
        {
            var names = new Stack<string>();
            for (Transform t = component.transform; t != null; t = t.parent) names.Push(t.name);
            return kind + "_" + component.gameObject.scene.name + ",/" + string.Join("/", names.ToArray());
        }
        private static bool CheckPickup(Component component, string kind)
        {
            string key = ObjectKey(component, kind), name;
            if (!session.CollectibleLocations.TryGetValue(key, out name))
            {
                Report("no AP check lines up with " + key + "; pickup blocked.");
                return false;
            }
            if (Done(name)) { component.gameObject.SetActive(false); return false; }
            try
            {
                recordingPickup = true;
                if (session.RecordLocation(name)) return true;
                Report("couldn't save " + name + " safely; pickup blocked.");
            }
            catch (Exception ex) { Report("couldn't save " + name + " safely: " + ex.Message); }
            finally { recordingPickup = false; }
            return false;
        }
        private static void Record(string name)
        {
            if (Done(name)) return;
            try { if (!session.RecordLocation(name)) Report("couldn't save " + name + " safely."); }
            catch (Exception ex) { Report("couldn't save " + name + " safely: " + ex.Message); }
        }

        // Invoke after the gameplay scene has loaded and after a checked/pending snapshot changes.
        // This reconciles game-side pickup state with the server, including remotely checked items.
        public static void Reconcile()
        {
            if (!Active || recordingPickup || SceneManager.GetActiveScene().name != "ConbunnGame") return;
            RefreshProgression();
            var manager = SaveLoadManager.Instance;
            if (manager == null || manager.saveFileID < 0 || manager.saveFileID > 2) return;
            var coins = CoinList(manager);
            var cds = CdList(manager);
            if (coins == null || cds == null) return;
            coins.RemoveAll(x => x == null);
            cds.RemoveAll(x => x == null);
            foreach (var coin in Resources.FindObjectsOfTypeAll<CoinController>())
                ReconcilePickup(coin, "Coin", coins);
            foreach (var cd in Resources.FindObjectsOfTypeAll<CDController>())
                if (ContentRuntime.CDChecks) ReconcilePickup(cd, "Cd", cds);
            ReconcileSkins(manager);
            Recount(manager, coins, cds);
        }
        // Call after the gameplay scene and whenever inventory changes, preferably after the
        // game's EnterFileActions; Resources includes inactive objects so pads can reappear.
        public static void RefreshProgression()
        {
            if (!Active || SceneManager.GetActiveScene().name != "ConbunnGame") return;
            foreach (var trigger in Resources.FindObjectsOfTypeAll<TrampolinTrigger>())
            {
                if (trigger == null || !trigger.gameObject.scene.IsValid() || trigger.gameObject.scene.name != "ConbunnGame") continue;
                GameObject pad = trigger.transform.parent == null ? trigger.gameObject : trigger.transform.parent.gameObject;
                SetControlledVisibility(pad, Has("Bounce Pads"));
            }
            if (session.DoorObjects != null)
                foreach (var pair in session.DoorObjects)
                    SetChildrenVisible(GameObject.Find(pair.Value), Has(pair.Key));
            SetChildrenVisible(GameObject.Find("Subzonas/PX Subzona/Subzona Concierto Cardbun/ConciertoCardbun Terreno/ConciertoCardbun Terreno 6 (Puerta)"), false);
            SetChildrenVisible(GameObject.Find("Subzonas/PX Subzona/Subzona Concierto Cardbun/ConciertoCardbun Prompts/DetallesGrandes/MesaDJ"), Count("CD") >= session.CdsRequired);
            SetChildrenVisible(GameObject.Find("NPCs/Concierto Cardbun NPCs/MesaDJ"), Count("CD") >= session.CdsRequired);
        }
        private static void SetChildrenVisible(GameObject parent, bool visible)
        {
            if (parent == null) return;
            foreach (Transform child in parent.transform) SetControlledVisibility(child.gameObject, visible);
        }
        private static void SetControlledVisibility(GameObject obj, bool visible)
        {
            if (obj.activeSelf != visible) obj.SetActive(visible);
        }
        private static void ReconcilePickup(Component pickup, string kind, List<GameObject> list)
        {
            if (pickup == null || !pickup.gameObject.scene.IsValid() || pickup.gameObject.scene.name != "ConbunnGame") return;
            string name;
            if (!session.CollectibleLocations.TryGetValue(ObjectKey(pickup, kind), out name)) return;
            var obj = pickup.gameObject;
            bool done = Done(name);
            if (done)
            {
                if (!list.Contains(obj)) list.Add(obj);
                obj.SetActive(false);
            }
            else if (list.Remove(obj)) obj.SetActive(true);
        }
        private static List<GameObject> CoinList(SaveLoadManager manager)
        { return manager.saveFileID == 0 ? manager.coinsCollected0 : manager.saveFileID == 1 ? manager.coinsCollected1 : manager.coinsCollected2; }
        private static List<GameObject> CdList(SaveLoadManager manager)
        { return manager.saveFileID == 0 ? manager.cDsCollected0 : manager.saveFileID == 1 ? manager.cDsCollected1 : manager.cDsCollected2; }
        private static bool[] SkinList(SaveLoadManager manager)
        { return manager.saveFileID == 0 ? manager.skinUnlocked0 : manager.saveFileID == 1 ? manager.skinUnlocked1 : manager.skinUnlocked2; }
        public static void SyncCostumeFlags(PauseMenu menu, bool includeCosmetics)
        {
            if (!Active || menu == null || menu.skinArray == null || SaveLoadManager.Instance == null) return;
            var skins = SkinList(SaveLoadManager.Instance);
            for (int i = 1; i <= SkinLocations.Length && i < menu.skinArray.Length; i++)
                menu.skinArray[i].skinUnlocked = (ContentRuntime.CostumeChecks ? Done(SkinLocations[i - 1]) : skins[i]) ||
                    (includeCosmetics && ContentRuntime.CosmeticCostume(i));
        }
        private static void ReconcileSkins(SaveLoadManager manager)
        {
            if (!ContentRuntime.CostumeChecks) return;
            var skins = SkinList(manager);
            var menu = Object.FindObjectOfType<PauseMenu>();
            if (skins == null || skins.Length < 6) return;
            bool any = false;
            for (int i = 0; i < SkinLocations.Length; i++)
            {
                bool unlocked = Done(SkinLocations[i]);
                skins[i + 1] = unlocked;
                if (menu != null && menu.skinArray != null && menu.skinArray.Length > i + 1)
                    menu.skinArray[i + 1].skinUnlocked = unlocked || ContentRuntime.CosmeticCostume(i + 1);
                any |= unlocked || ContentRuntime.CosmeticCostume(i + 1);
            }
            manager.oneSkinUnlocked[manager.saveFileID] = any;
            if (menu != null && menu.skinChangeIcon != null) menu.skinChangeIcon.SetActive(any);
        }
        private static void Recount(SaveLoadManager manager, List<GameObject> coins, List<GameObject> cds)
        {
            int slot = manager.saveFileID;
            int[] areas = slot == 0 ? manager.collectablesAreas0 : slot == 1 ? manager.collectablesAreas1 : manager.collectablesAreas2;
            int[] globals = slot == 0 ? manager.collectablesGlobal0 : slot == 1 ? manager.collectablesGlobal1 : manager.collectablesGlobal2;
            if (areas == null || globals == null) return;
            // The game's save lists can contain duplicates after reloading the same scene.
            var uniqueCoins = coins.Distinct().Where(x => x != null && x.GetComponent<CoinController>() != null).ToArray();
            var uniqueCds = cds.Distinct().Where(x => x != null && x.GetComponent<CDController>() != null).ToArray();
            coins.Clear(); coins.AddRange(uniqueCoins);
            cds.Clear(); cds.AddRange(uniqueCds);
            Array.Clear(areas, 0, areas.Length); Array.Clear(globals, 0, globals.Length);
            foreach (var obj in uniqueCoins)
            {
                var c = obj.GetComponent<CoinController>(); AddCount(areas, globals, (int)c.coinLocation, (int)c.coinGlobal);
            }
            foreach (var obj in uniqueCds)
            {
                var c = obj.GetComponent<CDController>(); AddCount(areas, globals, (int)c.coinLocation, (int)c.coinGlobal);
            }
            int skinCount = 0;
            var skins = SkinList(manager);
            if (skins != null) for (int i = 0; i < SkinLocations.Length && i + 1 < skins.Length; i++)
                if (ContentRuntime.CostumeChecks ? Done(SkinLocations[i]) : skins[i + 1])
                { skinCount++; AddCount(areas, globals, SkinAreas[i], SkinGlobals[i]); }
            manager.monedasTotales[slot] = uniqueCoins.Length;
            manager.CDsTotales[slot] = uniqueCds.Length;
            manager.skinsTotales[slot] = skinCount;
        }
        private static void AddCount(int[] areas, int[] globals, int area, int global)
        {
            if (area >= 0 && area < areas.Length) areas[area]++;
            if (global >= 0 && global < globals.Length) globals[global]++;
        }
        private static IEnumerator Empty() { yield break; }

        // If reload failed after changing the save path, do not allow title input,
        // scene loading, or a quit-save using partially loaded in-memory data.
        [HarmonyPatch(typeof(MainMenuManager), "Update")]
        private static class FailedTitleInputPatch { private static bool Prefix() { return !attachmentFailed && (TitleInputBlocked == null || !TitleInputBlocked()); } }
        [HarmonyPatch(typeof(MainMenuManager), "MainMenuStartLoading")]
        private static class FailedTitleLoadPatch { private static bool Prefix() { return !attachmentFailed && (TitleInputBlocked == null || !TitleInputBlocked()); } }
        [HarmonyPatch(typeof(SaveLoadManager), "ApplicationQuitSave")]
        private static class FailedQuitSavePatch { private static bool Prefix() { return !attachmentFailed; } }

        // Rewired drives movement, actions, menus, and dialogue in this game. Do not
        // let typing into the connection form also control the character. Gameplay
        // keeps running; F8 uses Unity Input and remains available to close the panel.
        private static bool BlockGameInput()
        {
            return SceneManager.GetActiveScene().name == "ConbunnGame" &&
                GameplayInputBlocked != null && GameplayInputBlocked();
        }
        [HarmonyPatch(typeof(Rewired.Player), "GetAxisRaw", typeof(string))]
        private static class BlockAxisInput
        {
            private static void Postfix(Rewired.Player __instance, string __0, ref float __result)
            {
                if (BlockGameInput()) __result = 0f;
                else __result = ContentRuntime.RemapAxis(__instance, __0, __result);
            }
        }
        [HarmonyPatch]
        private static class BlockButtonInput
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (string name in new[] { "GetButton", "GetButtonDown", "GetButtonUp", "GetButtonRepeating" })
                    yield return AccessTools.Method(typeof(Rewired.Player), name, new[] { typeof(string) });
            }
            private static void Postfix(ref bool __result)
            { if (BlockGameInput()) __result = false; }
        }

        // Only redirect default Easy Save calls. Explicit third-party paths are not changed.
        [HarmonyPatch(typeof(ES3Settings), MethodType.Constructor, typeof(string), typeof(ES3Settings))]
        private static class SavePathPatch
        {
            private static void Prefix(ref string path) { if (Active && path == null) path = savePath; }
        }
        [HarmonyPatch(typeof(CoinController), "OnTriggerEnter")]
        private static class CoinPatch
        {
            private static bool Prefix(CoinController __instance, Collider other)
            { return !Active || !IsPlayer(other) || CheckPickup(__instance, "Coin"); }
        }
        [HarmonyPatch(typeof(CDController), "OnTriggerEnter")]
        private static class CdPatch
        {
            private static bool Prefix(CDController __instance, Collider other)
            { return !Active || !IsPlayer(other) || !ContentRuntime.CDChecks || CheckPickup(__instance, "Cd"); }
            private static void Postfix() { if (Active && !ContentRuntime.CDChecks) RefreshProgression(); }
        }
        [HarmonyPatch(typeof(SaveLoadManager), "LoadLists")]
        private static class LoadListsPatch { private static void Postfix() { if (Active) Reconcile(); } }
        private static void Blocked(string item)
        {
            if (session.BlockedTransition != null) session.BlockedTransition(item);
        }
        [HarmonyPatch(typeof(TransitionTrigger), "OnTriggerEnter")]
        private static class TransitionPatch
        {
            private static bool Prefix(TransitionTrigger __instance, Collider other)
            {
                if (!Active || !IsPlayer(other)) return true;
                if (ContentRuntime.BidirectionalGates && !__instance.isRespawn && !string.IsNullOrEmpty(__instance.ubicationPreciseData))
                {
                    string missing = ContentRuntime.MissingGate(__instance.name);
                    if (missing == null) return true;
                    Blocked(missing);
                    return false;
                }
                if (__instance.name == "TP_TelefericoVilla" || __instance.name == "TP_TelefericoPico")
                {
                    if (Has("Cable Car")) return true;
                    Blocked("Cable Car");
                    return false;
                }
                string item;
                if (!session.TransitionItems.TryGetValue(__instance.name, out item) || Has(item)) return true;
                Blocked(item);
                return false;
            }
        }
        [HarmonyPatch(typeof(PlayerDash), "Dash")]
        private static class DashPatch
        { private static bool Prefix(ref IEnumerator __result) { if (!Active || Has("Dash")) return true; __result = Empty(); return false; } }
        [HarmonyPatch(typeof(PlayerDash), "WaitForDash")]
        private static class DashBufferPatch
        { private static bool Prefix(ref IEnumerator __result) { if (!Active || Has("Dash")) return true; __result = Empty(); return false; } }
        [HarmonyPatch(typeof(TrampolinTrigger), "OnTriggerEnter")]
        private static class BouncePatch
        { private static bool Prefix(Collider other) { return !Active || !IsPlayer(other) || Has("Bounce Pads"); } }
        [HarmonyPatch(typeof(PorteriaPP), "PorteriaPPEnterFile")]
        private static class CablePatch
        {
            private static void Prefix() { if (Active) SaveLoadManager.Instance.telefericoUnlocked[SaveLoadManager.Instance.saveFileID] = true; }
            private static void Postfix(PorteriaPP __instance) { if (Active && __instance.cintasHolder != null) __instance.cintasHolder.SetActive(false); }
        }
        [HarmonyPatch(typeof(PauseMenu), "ProvideSkins")]
        private static class SkinPatch
        {
            private static bool Prefix(PauseMenu __instance, int i)
            {
                if (!Active || !ContentRuntime.CostumeChecks) return true;
                if (i < 1 || i > SkinLocations.Length) { Report("that skin number doesn't exist: " + i); return false; }
                string name = SkinLocations[i - 1];
                if (Done(name)) return false;
                try { recordingPickup = true; if (session.RecordLocation(name)) return true; }
                catch (Exception ex) { Report("couldn't save " + name + " safely: " + ex.Message); return false; }
                finally { recordingPickup = false; }
                Report("couldn't save " + name + " safely.");
                return false;
            }
        }
        [HarmonyPatch(typeof(DialogueManager), "IsExceptionSentences")]
        private static class DialoguePatch
        {
            // The vanilla shop reads the wardrobe's display flags. Cosmetic access
            // must not make Ara or the space merchant think their real reward was collected.
            private static void Prefix() { SyncCostumeFlags(Object.FindObjectOfType<PauseMenu>(), false); }
            private static void Postfix(Dialogue dialogue)
            {
                if (!Active || dialogue == null) return;
                int index = dialogue.englishName == "Taladra" ? 3 : dialogue.englishName == "Fuya" ? 5 : 0;
                var menu = Object.FindObjectOfType<PauseMenu>();
                bool collected = index != 0 && (ContentRuntime.CostumeChecks ? Done(SkinLocations[index - 1]) : SkinList(SaveLoadManager.Instance)[index]);
                if (index != 0 && menu != null && !collected)
                    menu.ProvideSkins(index, false, SkinAreas[index - 1], SkinGlobals[index - 1]);
            }
            private static Exception Finalizer(Exception __exception)
            { SyncCostumeFlags(Object.FindObjectOfType<PauseMenu>(), true); return __exception; }
        }
        [HarmonyPatch(typeof(CDConciertoUnlock), "OnTriggerEnter")]
        private static class ConcertDoorPatch
        {
            private static bool Prefix(CDConciertoUnlock __instance, Collider other)
            {
                if (!Active) return true;
                if (IsPlayer(other) && Count("CD") >= session.CdsRequired && !__instance.conciertoCDNecesario)
                    __instance.DesactivarPuertaConcierto();
                return false;
            }
        }
        [HarmonyPatch(typeof(NPCTextManager), "TriggerDialogue")]
        private static class NpcPatch
        {
            private static bool Prefix(NPCTextManager __instance)
            {
                if (!Active) return true;
                if (__instance.gameObject.name == "MrEntendido") Record("Talk to the Museum Book");
                if (__instance.gameObject.name != "MesaDJ") return true;
                if (Count("CD") < session.CdsRequired) return false;
                if (!goalReached)
                {
                    try { ES3.Save("AP_goal_reached", true); goalReached = true; }
                    catch (Exception ex) { Report("couldn't save the goal: " + ex.Message); return false; }
                }
                session.SendGoal();
                return true;
            }
        }
        [HarmonyPatch(typeof(PauseMenu), "Update")]
        private static class GoalDisplayPatch
        {
            private static void Postfix(PauseMenu __instance)
            {
                if (!Active) return;
                string label = Count("CD") + "/" + session.CdsRequired;
                if (__instance.cDUIText != null) __instance.cDUIText.text = label;
                if (__instance.cDUIText2 != null) __instance.cDUIText2.text = label;
            }
        }
    }
}
