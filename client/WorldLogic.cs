using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ConbunnArchipelago
{
    // Pure travel rules shared by gate enforcement, the check browser and trap destinations.
    public static class WorldLogic
    {
        public static IEnumerable<JArray> Edges(JObject data, bool bidirectional)
        { return data[bidirectional ? "edges" : "legacy_edges"].OfType<JArray>(); }

        public static HashSet<string> Reachable(JObject data, string from, Func<string, bool> has, bool bidirectional)
        {
            var reached = new HashSet<string> { from };
            bool changed;
            do
            {
                changed = false;
                foreach (var edge in Edges(data, bidirectional))
                    if ((string)edge[0] != "Menu" && reached.Contains((string)edge[0]) && edge[2].Values<string>().All(has))
                        changed |= reached.Add((string)edge[1]);
            } while (changed);
            return reached;
        }

        public static string MissingGate(JObject data, string trigger, Func<string, bool> has)
        {
            // Re-enter colliders use numbered copies of the same trigger names.
            int suffix = trigger.LastIndexOf(" (", StringComparison.Ordinal), number;
            if (suffix >= 0 && trigger.EndsWith(")") && int.TryParse(trigger.Substring(suffix + 2, trigger.Length - suffix - 3), out number))
                trigger = trigger.Substring(0, suffix);
            foreach (var gate in data["gates"].OfType<JObject>())
                if (gate["triggers"].Values<string>().Contains(trigger))
                    return gate["items"].Values<string>().FirstOrDefault(item => !has(item));
            return null;
        }

        public static IEnumerable<JArray> LocationRules(JObject data, string check, string area, bool bidirectional)
        {
            var rules = data["rules"][check] as JArray;
            return (rules == null ? Enumerable.Empty<JArray>() : rules.OfType<JArray>()).Where(rule =>
                !bidirectional || (string)rule[1] != "Transition Unlock: " + area);
        }
    }
}
