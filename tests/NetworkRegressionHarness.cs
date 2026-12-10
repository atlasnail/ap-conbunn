using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using ConbunnArchipelago;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[BepInPlugin("org.conbunn.snail.network-tests", "Snail Connection and Travel Tests", "0.5.1")]
[BepInDependency("org.conbunn.archipelago")]
public sealed class NetworkRegressionHarness : BaseUnityPlugin
{
    private string root;
    private readonly List<string> results = new List<string>();
    private ConbunnArchipelago.Plugin plugin;
    private ConnectionUI ui;
    private ArchipelagoClient client;
    private static bool inputOn;
    private static bool InjectAxis(string __0, ref float __result) { __result = inputOn && __0 == "PlayerX" ? .5f : 0; return false; }
    private void Awake()
    {
        root = Environment.GetEnvironmentVariable("SNAIL_TEST_GAME");
        if (string.IsNullOrEmpty(root) || !Path.GetFullPath(Application.dataPath).StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar))
        { enabled = false; Logger.LogError("Refusing to run outside the disposable game."); return; }
        new Harmony("org.conbunn.snail.network-tests.input").Patch(
            AccessTools.Method(typeof(Rewired.Player), "GetAxisRaw", new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(NetworkRegressionHarness), "InjectAxis"));
        StartCoroutine(Drive());
    }
    private static T Field<T>(object obj, string name) { return (T)AccessTools.Field(obj.GetType(), name).GetValue(obj); }
    private static object Call(object obj, string name, params object[] args) { return AccessTools.Method(obj.GetType(), name).Invoke(obj, args); }
    private void Assert(bool value, string message) { if (!value) throw new Exception(message); results.Add("PASS " + message); Logger.LogInfo(results.Last()); }
    private void Finish(string state) { File.WriteAllLines(Path.Combine(root, "network-result.txt"), new[] { state }.Concat(results)); Application.Quit(state == "PASS" ? 0 : 1); }
    private IEnumerator Drive()
    {
        var run = Run();
        while (true)
        {
            object next;
            try { if (!run.MoveNext()) break; next = run.Current; }
            catch (Exception ex) { results.Add("FAIL " + ex); Logger.LogError(ex); Finish("FAIL"); yield break; }
            yield return next;
        }
        Finish("PASS");
    }
    private void Cheat(string item) { Call(client, "Send", new Newtonsoft.Json.Linq.JObject { ["cmd"] = "Say", ["text"] = "!getitem " + item }); }
    private TransitionTrigger Gate(string name) { return Resources.FindObjectsOfTypeAll<TransitionTrigger>().First(t => t.gameObject.scene.name == "ConbunnGame" && t.name == name && !string.IsNullOrEmpty(t.ubicationPreciseData)); }
    private IEnumerator Run()
    {
        float deadline = Time.realtimeSinceStartup + 40;
        while ((SceneManager.GetActiveScene().name != "ConbunnTitle" || SaveLoadManager.Instance == null) && Time.realtimeSinceStartup < deadline) yield return null;
        plugin = Object.FindObjectOfType<ConbunnArchipelago.Plugin>();
        Assert(plugin != null, "real Unity client initialized");
        ui = Field<ConnectionUI>(plugin, "panel"); client = Field<ArchipelagoClient>(plugin, "client");
        if (Environment.GetEnvironmentVariable("SNAIL_NETWORK_LIVE") == "1")
        {
            using (var probe = new ArchipelagoClient())
            {
                bool prepared = false;
                probe.StateChanged += (state, status) => Logger.LogInfo("Live protocol: " + state + " " + status);
                probe.SessionConnected += () => {
                    probe.ValidateGameData(Field<Dictionary<string, long>>(plugin, "items"), Field<Dictionary<string, long>>(plugin, "locations"));
                    prepared = true;
                };
                string liveServer = Environment.GetEnvironmentVariable("SNAIL_LIVE_SERVER");
                string liveSlot = Environment.GetEnvironmentVariable("SNAIL_LIVE_SLOT");
                if (string.IsNullOrEmpty(liveServer) || string.IsNullOrEmpty(liveSlot)) throw new Exception("Live probe requires explicitly supplied server and slot environment variables.");
                probe.Connect(liveServer, liveSlot, "");
                deadline = Time.realtimeSinceStartup + 45;
                while (!prepared && probe.State != ArchipelagoClient.ConnectionState.Error && Time.realtimeSinceStartup < deadline)
                { probe.Update(); yield return null; }
                Assert(prepared && probe.IsConnected, "Unity Mono authenticated over TLS to the live server: " + probe.Status);
                Assert(probe.ServerAddress.StartsWith("wss://"), "scheme-less hosted address automatically chose wss");
                Assert(probe.PendingLocations.Length == 0 && !GameHooks.Active, "live probe changed no checks, goals or AP saves");
            }
            if (Environment.GetEnvironmentVariable("SNAIL_NETWORK_ONLY") == "1") yield break;
        }
        ui.ConnectRequested("127.0.0.1:39971", "RegressionTest", "");
        deadline = Time.realtimeSinceStartup + 25;
        while ((!client.IsConnected || !GameHooks.Active) && client.State != ArchipelagoClient.ConnectionState.Error && Time.realtimeSinceStartup < deadline) yield return null;
        Assert(client.IsConnected && GameHooks.Active, "local v0.5.1 session attached: " + ui.Status);
        Assert(GameHooks.SavePath.StartsWith(root, StringComparison.OrdinalIgnoreCase), "AP saves stay within disposable game");
        Call(MainMenuManager.Instance, "MainMenuStartLoading");
        deadline = Time.realtimeSinceStartup + 40;
        while ((SceneManager.GetActiveScene().name != "ConbunnGame" || Object.FindObjectOfType<PlayerMovement>() == null) && Time.realtimeSinceStartup < deadline) yield return null;
        yield return new WaitForSecondsRealtime(4);
        Assert(ContentRuntime.CurrentRegion == "Polystyrene Peak", "later start loaded at Polystyrene Peak");
        Assert(ContentRuntime.BidirectionalGates, "new seed selected bidirectional gate rules");
        Assert(ContentRuntime.TravelRegions().Contains("Polystyrene Peak"), "starting loading zone is recorded for fast travel");
        if (Environment.GetEnvironmentVariable("SNAIL_UI_ONLY") == "1")
        {
            ui.ShowTravel = true; ui.ShowPanel = false;
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(Path.Combine(root, "travel-051.png"));
            yield return new WaitForSecondsRealtime(1);
            ui.ShowTravel = false; ui.ShowChecks = true;
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(Path.Combine(root, "checks-051.png"));
            yield return new WaitForSecondsRealtime(1);
            ui.ShowChecks = false; ui.ShowPanel = true;
            client.FailConnection("Connection failed (wss): The remote server closed the connection. Stopped after 3 attempts; check the address and press Connect to retry.");
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(Path.Combine(root, "connection-051.png"));
            yield return new WaitForSecondsRealtime(1);
            Assert(File.Exists(Path.Combine(root, "travel-051.png")), "native fast-travel menu rendered");
            Assert(File.Exists(Path.Combine(root, "connection-051.png")), "persistent connection error panel rendered");
            yield break;
        }
        Assert(!client.Inventory.Any(i => i.ItemName == "Bounce Pads"), "later starts preserve the requested shuffled Bounce Pads setting");
        Assert(ContentRuntime.Checks().Any(c => c.Region == "Polystyrene Peak" && c.State == "Locked"), "memory keeps pad-dependent checks locked before pads arrive");
        var collider = GameObject.Find("Player").GetComponent<Collider>();
        var enter = Gate("TP_VillaSerpentinaEntrada"); var leave = Gate("TP_ForestaRecorteSalida");
        float before = TransitionController.Instance.positionXCT;
        Call(enter, "OnTriggerEnter", collider); Call(leave, "OnTriggerEnter", collider);
        Assert(TransitionController.Instance.positionXCT == before, "actual forward and reverse gate handlers block missing movement requirements");
        Cheat("Dash");
        deadline = Time.realtimeSinceStartup + 10;
        while (!client.Inventory.Any(i => i.ItemName == "Dash") && Time.realtimeSinceStartup < deadline) yield return null;
        Assert(ContentRuntime.MissingGate(enter.name) == "Transition Unlock: Ribbon Village" && ContentRuntime.MissingGate(leave.name) == "Transition Unlock: Ribbon Village", "both gate ends identify the same missing Ribbon unlock");
        Call(leave, "OnTriggerEnter", collider);
        Assert(TransitionController.Instance.positionXCT == before, "reverse exit cannot strand the player on the locked side");
        Cheat("Transition Unlock: Ribbon Village");
        deadline = Time.realtimeSinceStartup + 10;
        while (!client.Inventory.Any(i => i.ItemName == "Transition Unlock: Ribbon Village") && Time.realtimeSinceStartup < deadline) yield return null;
        Call(leave, "OnTriggerEnter", collider);
        yield return new WaitForSecondsRealtime(4);
        Assert(ContentRuntime.CurrentRegion == "Cutout Forest", "owning the gate permits the real reverse transition");
        Assert(ContentRuntime.TravelRegions().Contains("Cutout Forest"), "new arrival added its loading zone to the travel journal");
        Assert(!ContentRuntime.FastTravel("Cardbun Festival"), "fast travel rejects an unvisited zone");
        Assert(ContentRuntime.FastTravel("Polystyrene Peak"), "fast travel returns to a visited later zone without Bounce Pads");
        yield return new WaitForSecondsRealtime(4);
        Assert(ContentRuntime.CurrentRegion == "Polystyrene Peak", "fast travel completed through the game's transition pipeline");
        Assert(Mathf.Abs(Object.FindObjectOfType<PlayerMovement>().transform.position.x + 3797.81f) < 12f, "fast travel moved the real player to the destination");
        Assert(Mathf.Abs(ES3.Load("F_conniePosX", new float[3])[SaveLoadManager.Instance.saveFileID] + 3797.81f) < 12f, "fast-travel destination persisted despite the native save cooldown");
        Assert(ES3.Load("AP_fast_travel_regions", new string[0]).Contains("Cutout Forest"), "travel journal was saved durably");
        inputOn = true;
        Assert(Rewired.ReInput.players.GetPlayer(0).GetAxisRaw("PlayerX") == .5f, "injected gameplay axis reaches Rewired while travel menu is closed");
        ui.ShowTravel = true;
        Assert(Rewired.ReInput.players.GetPlayer(0).GetAxisRaw("PlayerX") == 0f, "travel menu blocks movement input");
        ui.ShowTravel = false; inputOn = false;
        Assert(ContentRuntime.ReachableRegions().Contains("Cutout Forest"), "memory includes a real return route through learned travel stops");
    }
}
