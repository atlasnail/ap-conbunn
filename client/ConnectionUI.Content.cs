using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ConbunnArchipelago
{
    public sealed partial class ConnectionUI
    {
        public bool UseTextFeed, ShowChecks, ShowTravel;
        public Action<bool> FeedModeChanged;
        private readonly List<string> feed = new List<string>();
        private readonly HashSet<string> feedAwards = new HashSet<string>();
        private CheckEntry[] checkRows = new CheckEntry[0];
        private Vector2 checkScroll, feedScroll;
        private Vector2 travelScroll;
        private string checkSearch = "";
        private int checkFilter;
        private float refreshAt;
        private GUIStyle feedStyle, checkStyle, filterStyle;

        // Escape server-provided text before adding Unity rich-text colour markup.
        private static string Safe(string value) { return (value ?? "").Replace("<", "‹").Replace(">", "›"); }
        private static string Colored(string text, string color) { return "<color=#" + color + ">" + Safe(text) + "</color>"; }
        private void PushFeed(string text)
        {
            if (feed.Count >= 80) feed.RemoveAt(0);
            feed.Add(Colored(Clock(), "9AA6B7") + "  " + text);
            feedScroll.y = float.MaxValue;
        }
        private void AddFeed(ToastNote note)
        {
            if (note.Kind == "note") PushFeed(Colored(note.Title, "E9EDF3") + ": " + Safe(note.Detail));
        }

        public void ReceiveItem(ArchipelagoItem item)
        {
            string key = item.SourceSlot + ":" + item.LocationId + ":" + item.Index;
            if (feedAwards.Add(key))
                PushFeed("Received " + Colored(item.ItemName, (item.Flags & 4) != 0 ? "F29AAD" : "99DEAA") +
                    " from " + Colored(item.SourcePlayer, "D8B6FF") + " at " + Colored(item.LocationName, "9FCFFF"));
            AwardArrived(item.LocationId, item.ItemName, item.SourcePlayer, item.LocationName, item.SourceSlot);
        }

        public void SentItem(ArchipelagoItem item, string receiver)
        {
            PushFeed("Sent " + Colored(item.ItemName, "99DEAA") + " to " + Colored(receiver, "D8B6FF") +
                " from " + Colored(item.LocationName, "9FCFFF"));
            Enqueue(new ToastNote { Time = Clock(), Kind = "sent", Title = item.ItemName + " → " + receiver, Detail = item.LocationName });
        }

        private void ToggleFeed()
        {
            UseTextFeed = !UseTextFeed;
            if (FeedModeChanged != null) FeedModeChanged(UseTextFeed);
        }
        private void RefreshChecks() { checkRows = ContentRuntime.Checks(); refreshAt = Time.realtimeSinceStartup + 1f; }
        private void UpdateContentUI()
        {
            if (Input.GetKeyDown(KeyCode.F7)) ToggleFeed();
            if (Input.GetKeyDown(KeyCode.F9)) { ShowChecks = !ShowChecks; if (ShowChecks) { ShowPanel = false; ShowTravel = false; RefreshChecks(); } }
            if (Input.GetKeyDown(KeyCode.F6)) { ShowTravel = !ShowTravel; if (ShowTravel) { ShowPanel = false; ShowChecks = false; } }
            if (ShowChecks && Time.realtimeSinceStartup >= refreshAt) RefreshChecks();
        }

        private void DrawContentUI(float width, float height)
        {
            if (feedStyle == null)
            {
                feedStyle = UI(12, new Color(.91f, .94f, .98f), false);
                feedStyle.richText = true;
                checkStyle = UI(13, new Color(.91f, .94f, .98f), false);
                filterStyle = new GUIStyle(secondaryButtonStyle) { fontSize = 12 };
            }
            string trap = ContentRuntime.TrapStatus;
            if (trap.Length > 0)
            {
                var rect = new Rect((width - 390f) * .5f, 18f, 390f, 42f);
                DrawCard(rect, panelTexture);
                var timerStyle = new GUIStyle(checkStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 18, fontStyle = FontStyle.Bold };
                timerStyle.normal.textColor = new Color(1f, .68f, .72f);
                GUI.Label(rect, trap, timerStyle);
            }
            if (UseTextFeed && !ShowChecks && !ShowTravel)
            {
                float w = 415f, h = Mathf.Min(230f, height * .34f), x = width - w - 18f, y = 18f;
                DrawCard(new Rect(x, y, w, h), panelTexture);
                GUI.Label(new Rect(x + 10f, y + 6f, w - 20f, 20f), "Item feed · F7 switches to cards", subtitleStyle);
                float rowWidth = w - 38f;
                float contentHeight = feed.Sum(line => feedStyle.CalcHeight(new GUIContent(line), rowWidth) + 6f);
                var view = new Rect(x + 10f, y + 30f, w - 20f, h - 38f);
                feedScroll = GUI.BeginScrollView(view, feedScroll, new Rect(0, 0, rowWidth, Mathf.Max(view.height, contentHeight)));
                float lineY = 0;
                foreach (string line in feed)
                {
                    float lineH = feedStyle.CalcHeight(new GUIContent(line), rowWidth);
                    GUI.Label(new Rect(0, lineY, rowWidth, lineH), line, feedStyle);
                    lineY += lineH + 6f;
                }
                GUI.EndScrollView();
            }
            if (ShowTravel) { DrawTravel(width, height); return; }
            if (!ShowChecks) return;
            float cw = Mathf.Min(920f, width - 40f), ch = Mathf.Min(600f, height - 60f);
            float cx = (width - cw) * .5f, cy = (height - ch) * .5f;
            DrawCard(new Rect(cx, cy, cw, ch), panelTexture);
            GUI.Label(new Rect(cx + 20, cy + 12, cw - 200, 32), "Archipelago Checks", titleStyle);
            if (GUI.Button(new Rect(cx + cw - 145, cy + 12, 125, 32), "Close (F9)", secondaryButtonStyle)) ShowChecks = false;
            if (GUI.Button(new Rect(cx + cw - 280, cy + 12, 125, 32), "Travel (F6)", filterStyle)) { ShowChecks = false; ShowTravel = true; }
            GUI.Label(new Rect(cx + 20, cy + 49, cw - 40, 36),
                "Current area: " + ContentRuntime.CurrentRegion + " · Available follows routes from here, including return gates and jump-pad requirements.", statusStyle);
            checkSearch = GUI.TextField(new Rect(cx + 20, cy + 91, cw - 410, 32), checkSearch, fieldStyle);
            string[] filters = { "All", "Available", "Remaining", "Done" };
            for (int i = 0; i < filters.Length; i++)
                if (GUI.Button(new Rect(cx + cw - 380 + i * 90, cy + 91, 85, 32),
                    (checkFilter == i ? "• " : "") + filters[i], filterStyle)) { checkFilter = i; checkScroll = Vector2.zero; }
            var rows = checkRows.Where(r => (checkSearch.Length == 0 ||
                (r.Name + " " + r.Region).IndexOf(checkSearch, StringComparison.OrdinalIgnoreCase) >= 0) &&
                (checkFilter == 0 || checkFilter == 1 && r.State == "Available" ||
                 checkFilter == 2 && r.State != "Done" || checkFilter == 3 && r.State == "Done")).ToArray();
            GUI.Label(new Rect(cx + 20, cy + 131, cw - 40, 24),
                checkRows.Count(r => r.State == "Done") + "/" + checkRows.Length + " confirmed · " + rows.Length + " shown · search by check or area", subtitleStyle);
            var viewport = new Rect(cx + 20, cy + 163, cw - 40, ch - 185);
            float rowW = viewport.width - 20;
            var heights = rows.Select(r => Mathf.Max(38f, checkStyle.CalcHeight(new GUIContent(r.Name), rowW * .54f) + 10f,
                checkStyle.CalcHeight(new GUIContent(r.Region), rowW * .30f) + 10f)).ToArray();
            checkScroll = GUI.BeginScrollView(viewport, checkScroll, new Rect(0, 0, rowW, heights.Sum()));
            float ry = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                checkStyle.normal.textColor = row.State == "Available" ? new Color(.6f, .9f, .69f) :
                    row.State == "Pending" ? new Color(1f, .83f, .5f) : row.State == "Done" ? new Color(.6f, .65f, .72f) : new Color(.88f, .91f, .97f);
                GUI.Label(new Rect(0, ry, rowW * .53f, heights[i]), row.Name, checkStyle);
                GUI.Label(new Rect(rowW * .55f, ry, rowW * .29f, heights[i]), row.Region, checkStyle);
                GUI.Label(new Rect(rowW * .86f, ry, rowW * .14f, heights[i]), row.State, checkStyle);
                ry += heights[i];
            }
            GUI.EndScrollView();
        }

        private void DrawTravel(float width, float height)
        {
            float w = Mathf.Min(670f, width - 40f), h = Mathf.Min(560f, height - 60f);
            float x = (width - w) * .5f, y = (height - h) * .5f;
            DrawCard(new Rect(x, y, w, h), panelTexture);
            GUI.Label(new Rect(x + 20, y + 12, w - 200, 36), "Loading-zone travel", titleStyle);
            if (GUI.Button(new Rect(x + w - 145, y + 14, 125, 32), "Close (F6)", secondaryButtonStyle)) ShowTravel = false;
            GUI.Label(new Rect(x + 20, y + 62, w - 40, 48),
                "Return to an area you've reached. Stops are saved with this AP session; travelling does not open gates or collect checks.", statusStyle);
            string[] destinations = ContentRuntime.TravelRegions();
            GUI.Label(new Rect(x + 20, y + 116, w - 40, 38),
                ContentRuntime.CanTravel ? "Current area: " + ContentRuntime.CurrentRegion : "Load your AP save and finish any pause screen, dialogue or transition to travel.", statusStyle);
            var view = new Rect(x + 20, y + 164, w - 40, h - 186);
            float rowWidth = view.width - 20f;
            travelScroll = GUI.BeginScrollView(view, travelScroll, new Rect(0, 0, rowWidth, Mathf.Max(view.height, destinations.Length * 48f)));
            for (int i = 0; i < destinations.Length; i++)
            {
                string destination = destinations[i];
                GUI.Label(new Rect(0, i * 48f, rowWidth - 112f, 42f), destination, checkStyle);
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && ContentRuntime.CanTravel;
                if (GUI.Button(new Rect(rowWidth - 100f, i * 48f + 3, 100f, 34f), "Travel", secondaryButtonStyle))
                {
                    if (ContentRuntime.FastTravel(destination)) ShowTravel = false;
                }
                GUI.enabled = enabled;
            }
            GUI.EndScrollView();
        }
    }
}
