using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using ConbunnArchipelago;
using Newtonsoft.Json.Linq;

internal static class ProtocolHarness
{
    private static void Require(bool value, string text) { if (!value) throw new Exception(text); Console.WriteLine("PASS " + text); }
    private static void Pump(ArchipelagoClient client, Func<bool> until, double seconds = 30)
    {
        var watch = Stopwatch.StartNew();
        while (!until() && watch.Elapsed.TotalSeconds < seconds) { client.Update(); Thread.Sleep(10); }
        client.Update();
        Require(until(), "operation completed: " + client.Status);
    }
    private static void Validate(ArchipelagoClient client)
    {
        var world = JObject.Parse(File.ReadAllText("client/Data/world-data.json"));
        var items = new Dictionary<string, long>(); var locations = new Dictionary<string, long>(); long id = 1;
        foreach (string kind in new[] { "unlocks", "abilities" }) foreach (string name in world[kind].Values<string>()) items.Add(name, id++);
        items.Add("CD", id++);
        foreach (string kind in new[] { "fillers", "traps" }) foreach (string name in world[kind].Values<string>()) items.Add(name, id++);
        id = 1;
        foreach (string kind in new[] { "npcs", "coins", "cds", "skins" }) foreach (var row in world[kind]) locations.Add((string)row[0], id++);
        foreach (string area in world["regions"].Values<string>()) locations.Add("Visit: " + area, id++);
        client.ValidateGameData(items, locations);
    }
    private static int Main(string[] args)
    {
        try
        {
            if (args[0] == "travel")
            {
                var world = JObject.Parse(File.ReadAllText("client/Data/world-data.json"));
                var held = new HashSet<string> { "Dash" };
                Func<string, bool> has = item => held.Contains(item);
                string ribbon = "Transition Unlock: Ribbon Village";
                Require(WorldLogic.MissingGate(world, "TP_VillaSerpentinaEntrada", has) == ribbon &&
                    WorldLogic.MissingGate(world, "TP_ForestaRecorteSalida", has) == ribbon, "Forest/Ribbon gate requires the same unlock in both directions");
                Require(!WorldLogic.Reachable(world, "Ribbon Village", has, true).Contains("Cutout Forest"), "no free reverse crossing without the gate unlock");
                held.Add(ribbon);
                Require(WorldLogic.MissingGate(world, "TP_VillaSerpentinaEntrada", has) == null &&
                    WorldLogic.MissingGate(world, "TP_ForestaRecorteSalida", has) == null, "one gate item opens both directions");
                held.Clear();
                Require(WorldLogic.Reachable(world, "Mountain Confetti", has, true).Contains("Ribbon Village"), "downhill paths match actual movement without pads");
                Require(!WorldLogic.Reachable(world, "Ribbon Village", has, true).Contains("Mountain Confetti"), "memory no longer claims an uphill return without pads");
                held.Add("Bounce Pads");
                Require(WorldLogic.Reachable(world, "Ribbon Village", has, true).Contains("Mountain Confetti"), "receiving pads makes the uphill return available");
                foreach (var gate in world["gates"].OfType<JObject>())
                {
                    held.Clear();
                    foreach (string item in gate["items"].Values<string>()) held.Add(item);
                    Require(gate["triggers"].Values<string>().All(t => WorldLogic.MissingGate(world, t, has) == null), "gate pair opens with its requirements: " + (string)gate["regions"][1]);
                    held.Clear();
                    Require(gate["triggers"].Values<string>().All(t => WorldLogic.MissingGate(world, t, has) != null), "gate pair closes without its requirements: " + (string)gate["regions"][1]);
                }
                return 0;
            }
            using (var client = new ArchipelagoClient())
            {
                bool prepared = false; int reconnects = 0;
                client.StateChanged += (state, text) => { Console.WriteLine(state + ": " + text); if (state == ArchipelagoClient.ConnectionState.Reconnecting && text == "Reconnecting…") reconnects++; };
                client.SessionConnected += () => { Validate(client); prepared = true; };
                client.Connect(args.Length > 1 ? args[1] : "127.0.0.1:39872", args.Length > 2 ? args[2] : "Fixture", "");
                if (args[0] == "failure")
                {
                    Pump(client, () => client.State == ArchipelagoClient.ConnectionState.Error, 40);
                    Require(reconnects == 2, "connection failure stops after exactly three attempts");
                }
                else
                {
                    Pump(client, () => prepared || client.State == ArchipelagoClient.ConnectionState.Error);
                    Require(prepared && client.IsConnected, "authenticated with verified game mapping before session preparation");
                    if (args[0] == "live") Require(client.ServerAddress.StartsWith("wss://"), "hosted connection uses secure WebSockets");
                    if (args[0] == "fixture")
                    {
                        var process = typeof(ArchipelagoClient).GetMethod("HandleMessage", BindingFlags.Instance | BindingFlags.NonPublic);
                        process.Invoke(client, new object[] { "[{\"cmd\":\"ReceivedItems\",\"index\":-1}]" });
                        Require(client.State == ArchipelagoClient.ConnectionState.Error && reconnects == 0, "invalid server data produces a stable error instead of a retry loop");
                    }
                    Require(client.PendingLocations.Length == 0, "probe sent no location checks");
                }
                string status = client.Status;
                for (int i = 0; i < 30; i++) { client.Update(); Thread.Sleep(10); }
                if (args[0] != "live") Require(client.State == ArchipelagoClient.ConnectionState.Error && client.Status == status, "error remains visible until a manual retry");
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
