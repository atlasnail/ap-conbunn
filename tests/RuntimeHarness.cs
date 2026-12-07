using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using ConbunnArchipelago;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[BepInPlugin("org.conbunn.snail.content-tests", "Snail Content Tests", "0.5.0")]
[BepInDependency("org.conbunn.archipelago")]
public sealed class RuntimeHarness : BaseUnityPlugin
{
    private readonly List<string> results = new List<string>();
    private ArchipelagoClient client;
    private ConnectionUI ui;
    private string root;
    private static bool inputOn;
    private static bool closeCD;
    private static bool InjectButtonUp(string __0, ref bool __result) { if (!closeCD || __0 != "PlayerTalk") return true; __result = true; return false; }
    private static bool InjectAxis(string __0, ref float __result)
    { __result = !inputOn ? 0f : __0 == "PlayerX" ? .25f : __0 == "PlayerY" ? .8f : 0f; return false; }
    private void Awake()
    {
        root = Environment.GetEnvironmentVariable("SNAIL_TEST_GAME");
        if (string.IsNullOrEmpty(root) || !Path.GetFullPath(Application.dataPath).StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar))
        { Logger.LogError("Refusing to run outside the disposable game."); enabled = false; return; }
        var harmony = new Harmony("org.conbunn.snail.content-tests");
        harmony.Patch(AccessTools.Method(typeof(Rewired.Player), "GetAxisRaw", new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(RuntimeHarness), "InjectAxis"));
        harmony.Patch(AccessTools.Method(typeof(Rewired.Player), "GetButtonUp", new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(RuntimeHarness), "InjectButtonUp"));
        StartCoroutine(Drive());
    }
    private static T Field<T>(object obj, string name) { return (T)AccessTools.Field(obj.GetType(), name).GetValue(obj); }
    private static object Call(object obj, string name, params object[] args) { return AccessTools.Method(obj.GetType(), name).Invoke(obj, args); }
    private void Assert(bool value, string description)
    { if (!value) throw new Exception(description); results.Add("PASS " + description); Logger.LogInfo(results.Last()); }
    private void Finish(string status)
    { File.WriteAllLines(Path.Combine(root, "content-result.txt"), new[] { status }.Concat(results)); Application.Quit(status == "PASS" ? 0 : 1); }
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
    private void Cheat(string item) { Call(client, "Send", new JObject { ["cmd"] = "Say", ["text"] = "!getitem " + item }); }
    private IEnumerator Run()
    {
        float deadline = Time.realtimeSinceStartup + 40;
        while ((SceneManager.GetActiveScene().name != "ConbunnTitle" || SaveLoadManager.Instance == null) && Time.realtimeSinceStartup < deadline) yield return null;
        var plugin = Object.FindObjectOfType<ConbunnArchipelago.Plugin>();
        Assert(plugin != null, "client loaded in real Unity title scene");
        ui = Field<ConnectionUI>(plugin, "panel"); client = Field<ArchipelagoClient>(plugin, "client");
        ui.ConnectRequested("127.0.0.1:39971", "ContentTest", "");
        deadline = Time.realtimeSinceStartup + 30;
        while ((!client.IsConnected || !GameHooks.Active) && Time.realtimeSinceStartup < deadline) yield return null;
        Assert(client.IsConnected && GameHooks.Active && !GameHooks.AttachmentFailed, "real AP server accepted new slot data: " + ui.Status);
        Assert(GameHooks.SavePath.StartsWith(root, StringComparison.OrdinalIgnoreCase), "AP save is isolated inside disposable game");
        Call(MainMenuManager.Instance, "MainMenuStartLoading");
        deadline = Time.realtimeSinceStartup + 40;
        while ((SceneManager.GetActiveScene().name != "ConbunnGame" || Object.FindObjectOfType<PlayerMovement>() == null) && Time.realtimeSinceStartup < deadline) yield return null;
        yield return new WaitForSecondsRealtime(4);
        Assert(SceneManager.GetActiveScene().name == "ConbunnGame", "real gameplay loaded through title loader");
        if (Environment.GetEnvironmentVariable("SNAIL_UI_ONLY") == "1")
        {
            ui.ShowChecks = true;
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(Path.Combine(root, "checks.png"));
            yield return new WaitForSecondsRealtime(1);
            ui.ShowChecks = false; ui.UseTextFeed = true;
            var sample = new ArchipelagoItem();
            foreach (var pair in new Dictionary<string, object> { { "ItemName", "Bounce Pads" }, { "LocationName", "Talk to the Museum Book" },
                { "SourcePlayer", "A musical friend" }, { "SourceSlot", 2 }, { "LocationId", 999L }, { "Index", 999 } })
                AccessTools.Property(typeof(ArchipelagoItem), pair.Key).SetValue(sample, pair.Value, null);
            ui.ReceiveItem(sample); ui.SentItem(sample, "Another player");
            AccessTools.Field(typeof(ContentRuntime), "activeTrap").SetValue(null, "Movement Trap");
            AccessTools.Field(typeof(ContentRuntime), "remaining").SetValue(null, 10f);
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(Path.Combine(root, "feed.png"));
            yield return new WaitForSecondsRealtime(1);
            Assert(File.Exists(Path.Combine(root, "checks.png")) && File.Exists(Path.Combine(root, "feed.png")), "native rendered browser, feed and trap HUD captured");
            yield break;
        }
        var m = SaveLoadManager.Instance;
        Assert(ContentRuntime.CurrentRegion == "Paper Bay", "randomized start logic and live game agree on Paper Bay");
        Assert(Mathf.Abs(Object.FindObjectOfType<PlayerMovement>().transform.position.x - 5928.82f) < 12f, "player spawned at chosen entrance");
        Assert(ContentRuntime.Checks().Length == 273, "memory browser excludes disabled CD and costume checks and includes 22 visits");
        Assert(ContentRuntime.Checks().Any(c => c.Name == "Visit: Paper Bay" && c.State == "Done"), "arrival visit was acknowledged by real AP server");
        int costume = m.skinIndex[m.saveFileID];
        Assert(costume >= 0 && costume < 6, "transition costume is a valid game costume");
        var pads = Resources.FindObjectsOfTypeAll<TrampolinTrigger>().Where(t => t.gameObject.scene.name == "ConbunnGame").ToArray();
        Assert(pads.Length > 0 && pads.All(t => !t.gameObject.activeInHierarchy), "Bounce Pads are gated before receiving their item");
        Cheat("Bounce Pads"); Cheat("Dash");
        deadline = Time.realtimeSinceStartup + 10;
        while (!client.Inventory.Any(i => i.ItemName == "Bounce Pads") && Time.realtimeSinceStartup < deadline) yield return null;
        Assert(pads.Any(t => t.transform.parent.gameObject.activeSelf), "received Bounce Pads restore physical pads");
        var rp = Rewired.ReInput.players.GetPlayer(0);
        inputOn = true;
        Assert(Mathf.Abs(rp.GetAxisRaw("PlayerX") - .25f) < .001f, "normal Rewired movement reaches keyboard/controller boundary");
        ui.ShowChecks = true;
        Assert(rp.GetAxisRaw("PlayerX") == 0f, "check browser blocks gameplay input");
        ui.ShowChecks = false;
        inputOn = false;
        // Directly invoke an actual CD trigger to validate native collection, rather than
        // claiming this is a normal physics-driven pickup or a full playthrough.
        var cd = Resources.FindObjectsOfTypeAll<CDController>().First(c => c.gameObject.scene.name == "ConbunnGame");
        int localBefore = ContentRuntime.LocalCDCount;
        int checkBefore = client.PendingLocations.Length + client.CheckedLocations.Length;
        Call(cd, "OnTriggerEnter", GameObject.Find("Player").GetComponent<Collider>());
        yield return new WaitForSecondsRealtime(3);
        Assert(ContentRuntime.LocalCDCount == localBefore + 1, "CD checks off keeps physical CDs as local goal progress");
        Assert(client.PendingLocations.Length + client.CheckedLocations.Length == checkBefore, "native CD does not send a disabled AP check");
        var cdScreen = Object.FindObjectOfType<CDConseguido>();
        cdScreen.puedesSalirCDGet = true;
        closeCD = true; Call(cdScreen, "Update"); closeCD = false;
        Assert(Time.timeScale == 1f && !Object.FindObjectOfType<PauseMenu>().estaPausa, "real CD screen close handler restores gameplay");
        var menu = Object.FindObjectOfType<PauseMenu>();
        // Wearing Ara's first costume cosmetically must not skip her real reward.
        int coinsBeforeShop = m.monedasTotales[m.saveFileID];
        m.monedasTotales[m.saveFileID] = 50;
        m.skinIndex[m.saveFileID] = 1; menu.skinArray[1].skinUnlocked = true;
        DialogueManager.Instance.IsExceptionSentences(new Dialogue { englishName = "Ara", isExceptionID = 0 }, new string[0], 1);
        var nativeSkins = m.saveFileID == 0 ? m.skinUnlocked0 : m.saveFileID == 1 ? m.skinUnlocked1 : m.skinUnlocked2;
        Assert(nativeSkins[1] && !nativeSkins[2], "cosmetic costume does not skip Ara's first real reward when costume checks are off");
        m.monedasTotales[m.saveFileID] = coinsBeforeShop;
        foreach (string item in JObject.Parse(File.ReadAllText(Path.Combine(Paths.PluginPath, "ConbunnArchipelago/Data/world-data.json")))["unlocks"].Values<string>()) Cheat(item);
        yield return new WaitForSecondsRealtime(2);
        Cheat("Movement Trap");
        deadline = Time.realtimeSinceStartup + 12;
        while (!ContentRuntime.TrapStatus.StartsWith("Movement Trap") && Time.realtimeSinceStartup < deadline) yield return null;
        Assert(ContentRuntime.TrapStatus.StartsWith("Movement Trap"), "new trap starts with visible ten-second timer");
        inputOn = true;
        Assert(Mathf.Abs(Mathf.Abs(rp.GetAxisRaw("PlayerX")) - .8f) < .001f && Mathf.Abs(Mathf.Abs(rp.GetAxisRaw("PlayerY")) - .25f) < .001f,
            "movement trap exchanges both Rewired gameplay axes without recursive corruption");
        inputOn = false;
        float timer = (float)AccessTools.Field(typeof(ContentRuntime), "remaining").GetValue(null);
        ui.ShowChecks = true;
        yield return new WaitForSecondsRealtime(.5f);
        Assert(Mathf.Abs((float)AccessTools.Field(typeof(ContentRuntime), "remaining").GetValue(null) - timer) < .1f, "trap timer pauses while reading the check browser");
        ui.ShowChecks = false;
        yield return new WaitForSecondsRealtime(10.5f);
        inputOn = true;
        Assert(ContentRuntime.TrapStatus == "" && Mathf.Abs(rp.GetAxisRaw("PlayerX") - .25f) < .001f, "movement directions restore after ten gameplay seconds");
        inputOn = false;
        Cheat("Sluggish Trap");
        deadline = Time.realtimeSinceStartup + 12;
        while (!ContentRuntime.TrapStatus.StartsWith("Sluggish Trap") && Time.realtimeSinceStartup < deadline) yield return null;
        Assert(ContentRuntime.TrapStatus.StartsWith("Sluggish Trap"), "sluggish trap activates independently");
        var movement = Object.FindObjectOfType<PlayerMovement>();
        inputOn = true;
        yield return new WaitForFixedUpdate();
        float horizontal = new Vector2(movement.rb.velocity.x, movement.rb.velocity.z).magnitude;
        Assert(Mathf.Abs(horizontal - movement.movimientoVelocidad * .5f) < .1f, "sluggish trap halves actual normalized movement speed");
        inputOn = false;
        yield return new WaitForSecondsRealtime(10.5f);
        Cheat("Teleport Trap");
        yield return new WaitForSecondsRealtime(7);
        var saved = ES3.Load("AP_trap_state", new ContentRuntime.TrapSave());
        Assert(saved.Pending != null && saved.Pending.Length == 0, "teleport trap consumed once through game's transition pipeline");
        Assert(saved.Index >= 0, "trap history cursor is saved with the queue");
        int received = client.Inventory.Length;
        client.Disconnect(); client.Resume("127.0.0.1:39971", "ContentTest", "");
        yield return new WaitForSecondsRealtime(3);
        Assert(client.IsConnected && client.Inventory.Length == received && ContentRuntime.TrapStatus == "", "reconnect keeps inventory and does not replay consumed traps");
        // Source slots with overlapping numeric location IDs must produce separate cards.
        ui.PairChecks = false;
        int cardsBefore = Field<HashSet<string>>(ui, "handledAwards").Count;
        ui.AwardArrived(987654321, "Fans", "Player 2", "Check", 2);
        ui.AwardArrived(987654321, "Fans", "Player 3", "Check", 3);
        ui.AwardArrived(987654321, "Fans", "Player 3", "Check", 3);
        Assert(Field<HashSet<string>>(ui, "handledAwards").Count == cardsBefore + 2, "different players' overlapping check IDs notify separately and duplicates notify once");
    }
}
