using System;
using System.Collections.Generic;
using UnityEngine;

namespace ConbunnArchipelago
{
    /// <summary>
    /// Plain connection dialog, plus the notification feed. The panel stays out of the
    /// way and uses a high-contrast, readable layout; the cards keep the in-game styling.
    /// </summary>
    public sealed partial class ConnectionUI : MonoBehaviour
    {
        public string Address = "archipelago.gg:38281";
        public string Slot = "";
        public string Password = "";
        public Action<string, string, string> ConnectRequested;
        public Action DisconnectRequested;
        public bool Connected;
        public bool Connecting;
        public bool ShowPanel = true;
        // Pair a check with the item it produced only in a solo seed; multiworld items come from elsewhere.
        public bool PairChecks = true;
        public string Status = "Not connected";

        private const int MaxPending = 120;
        private const int MaxVisible = 4;
        private const float ToastLifetime = 7f;
        private const float ToastFadeIn = 0.18f;
        private const float ToastFadeOut = 0.9f;
        private const float AwardHold = 0.45f;

        private static readonly Color Ink = new Color(.20f, .13f, .09f);
        private static readonly Color Pencil = new Color(.42f, .35f, .27f);
        private static readonly Color ToastMuted = new Color(.30f, .23f, .16f);
        private static readonly Color ToastBlue = new Color(.16f, .31f, .40f);
        private static readonly Color MarkerRed = new Color(.68f, .24f, .19f);
        private static readonly Color MarkerBlue = new Color(.20f, .38f, .48f);
        private static readonly Color MarkerGreen = new Color(.18f, .42f, .25f);
        private static readonly Color ToastCream = new Color(.95f, .91f, .82f);

        private readonly object toastLock = new object();
        private readonly Queue<ToastNote> pending = new Queue<ToastNote>();
        private readonly List<ToastNote> visible = new List<ToastNote>();
        private readonly List<WaitingAward> waitingAwards = new List<WaitingAward>();
        private readonly Dictionary<long, PendingCheck> pendingChecks = new Dictionary<long, PendingCheck>();
        // A location can only be collected once per seed. Keep local guards as well as
        // the client's checked/pending sets so a repeated server update cannot toast twice.
        private readonly HashSet<long> handledChecks = new HashSet<long>();
        private readonly HashSet<string> handledAwards = new HashSet<string>();

        private string blockedItem;
        private string blockedLine;
        private float blockedAt;
        private float blockedUntil;

        private bool cursorCaptured;
        private bool restoreFocus;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;
        private bool stylesReady;
        private Font handFont;
        private Font uiFont;
        private Texture2D panelTexture;
        private Texture2D toastTexture;
        private Texture2D fieldTexture;
        private Texture2D fieldFocusTexture;
        private Texture2D buttonTexture;
        private Texture2D buttonHoverTexture;
        private Texture2D tapeTexture;
        private Texture2D whiteTexture;
        private GUIStyle fieldStyle;
        private GUIStyle buttonStyle;
        private GUIStyle secondaryButtonStyle;
        private GUIStyle titleStyle;
        private GUIStyle subtitleStyle;
        private GUIStyle statusStyle;
        private GUIStyle toastKindStyle;
        private GUIStyle toastTimeStyle;
        private GUIStyle toastTitleStyle;
        private GUIStyle toastDetailStyle;
        private GUIStyle wallTitleStyle;
        private GUIStyle wallNeedStyle;

        private sealed class ToastNote
        {
            public string Time;
            public string Kind;
            public string Title;
            public string Detail;
            public float CreatedAt;
            public float ExpiresAt;
        }

        private sealed class WaitingAward
        {
            public long LocationId;
            public string Item;
            public string SourcePlayer;
            public string LocationName;
            public string Time;
            public float ArrivedAt;
        }

        private sealed class PendingCheck
        {
            public string Name;
        }

        /// <summary>Queue a small note. Safe to call from a network callback.</summary>
        public void Toast(string title, string message)
        {
            Enqueue(new ToastNote { Time = Clock(), Kind = "note", Title = title ?? "", Detail = message ?? "" });
        }

        /// <summary>The server confirmed one of our checks. It is shown only once its item is known.</summary>
        public void CheckPicked(long locationId, string checkName)
        {
            // In a multiworld the item at this check belongs to someone else, so the
            // check itself is not a notification; the received-item card is.
            if (!PairChecks) return;
            if (!handledChecks.Add(locationId)) return;

            for (int i = waitingAwards.Count - 1; i >= 0; i--)
            {
                if (waitingAwards[i].LocationId != locationId) continue;
                WaitingAward award = waitingAwards[i];
                waitingAwards.RemoveAt(i);
                Enqueue(new ToastNote
                {
                    Time = Clock(), Kind = "got", Title = award.Item, Detail = checkName
                });
                return;
            }
            if (pendingChecks.Count >= 50)
            {
                foreach (long pendingId in pendingChecks.Keys)
                {
                    pendingChecks.Remove(pendingId);
                    break;
                }
            }
            pendingChecks[locationId] = new PendingCheck { Name = checkName };
        }

        /// <summary>An item arrived. It waits a moment in case the matching check is right behind it.</summary>
        public void AwardArrived(long locationId, string itemName, string sourcePlayer, string locationName, int sourceSlot = 0)
        {
            // Ignore duplicated history for a real location. Starting inventory has
            // locationId -2 and must still be allowed through if it ever arrives late.
            if (locationId > 0 && !handledAwards.Add(sourceSlot + ":" + locationId)) return;
            if (!PairChecks)
            {
                Enqueue(new ToastNote { Time = Clock(), Kind = "received", Title = itemName, Detail = From(sourcePlayer, locationName) });
                return;
            }
            PendingCheck check;
            if (pendingChecks.TryGetValue(locationId, out check))
            {
                pendingChecks.Remove(locationId);
                Enqueue(new ToastNote { Time = Clock(), Kind = "got", Title = itemName, Detail = check.Name });
                return;
            }
            if (waitingAwards.Count >= 50) waitingAwards.RemoveAt(0);
            waitingAwards.Add(new WaitingAward
            {
                LocationId = locationId, Item = itemName, SourcePlayer = sourcePlayer,
                LocationName = locationName, Time = Clock(), ArrivedAt = Time.realtimeSinceStartup
            });
        }

        /// <summary>Someone bumped a transition they don't have the thing for yet.</summary>
        public void ShowBlocked(string item)
        {
            if (string.IsNullOrEmpty(item)) item = "something";
            if (item == blockedItem && Time.realtimeSinceStartup < blockedUntil) return;
            bool isTransition = item.StartsWith("Transition Unlock: ", StringComparison.Ordinal);
            string label = isTransition ? item.Substring("Transition Unlock: ".Length) : item;
            blockedItem = item;
            blockedLine = isTransition
                ? "you haven't found the way to " + label + " yet."
                : "you haven't found " + label + " yet.";
            blockedAt = Time.realtimeSinceStartup;
            blockedUntil = blockedAt + 3.4f;
        }

        private void Enqueue(ToastNote note)
        {
            lock (toastLock)
            {
                AddFeed(note);
                if (pending.Count >= MaxPending) pending.Dequeue();
                pending.Enqueue(note);
            }
        }

        private static string Clock()
        {
            return DateTime.Now.ToString("HH:mm:ss");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                ShowPanel = !ShowPanel;
                if (ShowPanel) { ShowChecks = false; ShowTravel = false; }
            }
            UpdateContentUI();

            if (ShowPanel || ShowChecks || ShowTravel)
            {
                if (!cursorCaptured)
                {
                    previousCursorLock = Cursor.lockState;
                    previousCursorVisible = Cursor.visible;
                    cursorCaptured = true;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (cursorCaptured)
            {
                ReleaseCursor();
                restoreFocus = true;
            }

            float now = Time.realtimeSinceStartup;
            for (int i = visible.Count - 1; i >= 0; i--)
                if (visible[i].ExpiresAt <= now)
                    visible.RemoveAt(i);

            // Items that never got paired with one of our checks get their own little card.
            for (int i = waitingAwards.Count - 1; i >= 0; i--)
            {
                WaitingAward award = waitingAwards[i];
                if (now - award.ArrivedAt < AwardHold) continue;
                waitingAwards.RemoveAt(i);
                Enqueue(new ToastNote { Time = award.Time, Kind = "received", Title = award.Item,
                    Detail = From(award.SourcePlayer, award.LocationName) });
            }

            lock (toastLock)
            {
                while (visible.Count < MaxVisible && pending.Count > 0)
                {
                    ToastNote note = pending.Dequeue();
                    note.CreatedAt = now;
                    note.ExpiresAt = now + ToastLifetime;
                    visible.Add(note);
                }
            }
        }

        private void ReleaseCursor()
        {
            if (!cursorCaptured) return;
            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
            cursorCaptured = false;
        }

        private void OnDisable()
        {
            ReleaseCursor();
            restoreFocus = true;
        }

        private void OnDestroy()
        {
            DestroyTexture(panelTexture);
            DestroyTexture(toastTexture);
            DestroyTexture(fieldTexture);
            DestroyTexture(fieldFocusTexture);
            DestroyTexture(buttonTexture);
            DestroyTexture(buttonHoverTexture);
            DestroyTexture(tapeTexture);
            DestroyTexture(whiteTexture);
            if (handFont != null) Destroy(handFont);
            if (uiFont != null) Destroy(uiFont);
        }

        private static void DestroyTexture(Texture2D texture)
        {
            if (texture != null) Destroy(texture);
        }

        private void OnGUI()
        {
            // FocusControl must be called during OnGUI, not when F8 is polled.
            if (restoreFocus)
            {
                GUI.FocusControl(null);
                GUIUtility.keyboardControl = 0;
                restoreFocus = false;
            }
            bool wallUp = Time.realtimeSinceStartup < blockedUntil;
            if (!ShowPanel && !ShowChecks && !ShowTravel && visible.Count == 0 && !UseTextFeed && !wallUp && ContentRuntime.TrapStatus == "") return;
            EnsureStyles();

            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            if (scale <= 0f) return;
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            GUI.color = Color.white;
            try
            {
                if (wallUp) DrawWall(width, height);
                if (!UseTextFeed) DrawToasts(width);
                DrawContentUI(width, height);
                if (ShowPanel) DrawPanel(width, height);
            }
            finally
            {
                GUI.matrix = oldMatrix;
                GUI.color = oldColor;
            }
        }

        private void DrawPanel(float width, float height)
        {
            const float cardWidth = 420f;
            const float cardHeight = 460f;
            float x = (width - cardWidth) * .5f;
            float y = (height - cardHeight) * .5f;
            float left = x + 24f;
            const float fieldWidth = 372f;

            GUI.color = Color.white;
            DrawCard(new Rect(x, y, cardWidth, cardHeight), panelTexture);
            DrawBorder(new Rect(x, y, cardWidth, cardHeight), new Color(.26f, .31f, .38f), 1f);
            GUI.Label(new Rect(left, y + 14, fieldWidth, 34), "Archipelago Connect", titleStyle);
            DrawBorder(new Rect(left, y + 54, fieldWidth, 1), new Color(.26f, .31f, .38f), 0f);

            GUI.Label(new Rect(left, y + 66, fieldWidth, 18), "Server", subtitleStyle);
            GUI.SetNextControlName("ap-address");
            Address = GUI.TextField(new Rect(left, y + 86, fieldWidth, 38), Address ?? "", fieldStyle);

            GUI.Label(new Rect(left, y + 134, fieldWidth, 18), "Slot", subtitleStyle);
            GUI.SetNextControlName("ap-slot");
            Slot = GUI.TextField(new Rect(left, y + 154, fieldWidth, 38), Slot ?? "", fieldStyle);

            GUI.Label(new Rect(left, y + 202, fieldWidth, 18), "Password", subtitleStyle);
            GUI.SetNextControlName("ap-password");
            Password = GUI.PasswordField(new Rect(left, y + 222, fieldWidth, 38), Password ?? "", '•', fieldStyle);

            GUI.Label(new Rect(left, y + 268, fieldWidth, 70), Status ?? "", statusStyle);

            bool previousEnabled = GUI.enabled;
            try
            {
                if (GUI.Button(new Rect(left, y + 350, 236, 40),
                        Connected ? "Disconnect" : (Connecting ? "Cancel" : "Connect"), buttonStyle))
                {
                    if (Connected || Connecting)
                    {
                        if (DisconnectRequested != null) DisconnectRequested();
                    }
                    else if (ConnectRequested != null)
                        ConnectRequested(Address.Trim(), Slot.Trim(), Password);
                }
            }
            finally { GUI.enabled = previousEnabled; }
            if (GUI.Button(new Rect(left + 248, y + 350, 124, 40), "Close (F8)", secondaryButtonStyle))
                ShowPanel = false;
            if (GUI.Button(new Rect(left, y + 402, 116, 34), UseTextFeed ? "Feed (F7)" : "Toasts (F7)", filterStyle)) ToggleFeed();
            if (GUI.Button(new Rect(left + 128, y + 402, 116, 34), "Checks (F9)", filterStyle))
            { ShowPanel = false; ShowChecks = true; RefreshChecks(); }
            if (GUI.Button(new Rect(left + 256, y + 402, 116, 34), "Travel (F6)", filterStyle))
            { ShowPanel = false; ShowChecks = false; ShowTravel = true; }
        }

        private void DrawToasts(float width)
        {
            const float toastWidth = 360f;
            const float toastHeight = 96f;
            float x = width - toastWidth - 18f;
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < visible.Count; i++)
            {
                ToastNote note = visible[i];
                float alpha = Mathf.Clamp(Mathf.Min((now - note.CreatedAt) / ToastFadeIn,
                    (note.ExpiresAt - now) / ToastFadeOut), 0f, 1f);
                if (alpha <= 0f) continue;
                float y = 18f + i * (toastHeight + 8f) - (1f - alpha) * 5f;
                Rect rect = new Rect(x, y, toastWidth, toastHeight);
                Color oldColor = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, alpha);

                DrawCard(rect, toastTexture);
                DrawBorder(rect, Ink, 2f);
                DrawTape(new Rect(rect.x + rect.width * .5f - 42f, rect.y + 1f, 84f, 18f), -1.5f);
                Color kindColor = KindColor(note.Kind);
                DrawBorder(new Rect(rect.x + 10f, rect.y + 11f, 5f, rect.height - 22f), kindColor, 0f);

                float left = rect.x + 22f;
                float contentWidth = rect.width - 44f;
                Color oldKindColor = toastKindStyle.normal.textColor;
                toastKindStyle.normal.textColor = kindColor;
                GUI.Label(new Rect(left, rect.y + 5f, 210f, 20f), note.Kind ?? "", toastKindStyle);
                toastKindStyle.normal.textColor = oldKindColor;
                GUI.Label(new Rect(rect.x + rect.width - 100f, rect.y + 5f, 78f, 20f), note.Time ?? "", toastTimeStyle);
                GUI.Label(new Rect(left, rect.y + 26f, contentWidth, 36f), Fit(note.Title, toastTitleStyle, contentWidth, 2), toastTitleStyle);
                if (!string.IsNullOrEmpty(note.Detail))
                    GUI.Label(new Rect(left, rect.y + 64f, contentWidth, 30f), Fit(note.Detail, toastDetailStyle, contentWidth, 2), toastDetailStyle);

                GUI.color = oldColor;
            }
        }

        private static string Fit(string text, GUIStyle style, float width, int maxLines)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            float lineHeight = style.lineHeight > 0f ? style.lineHeight : style.fontSize + 4f;
            float maxHeight = lineHeight * maxLines + 1f;
            if (Fits(text, style, width, maxHeight)) return text;

            int low = 0, high = text.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                string candidate = text.Substring(0, mid).TrimEnd() + "\u2026";
                if (Fits(candidate, style, width, maxHeight)) low = mid;
                else high = mid - 1;
            }
            string fitted = low > 0 ? text.Substring(0, low).TrimEnd() : "";
            return fitted.Length > 0 ? fitted + "\u2026" : "\u2026";
        }

        private static bool Fits(string text, GUIStyle style, float width, float maxHeight)
        {
            GUIContent content = new GUIContent(text);
            if (style.CalcHeight(content, width) > maxHeight) return false;
            return text.IndexOf(' ') >= 0 || style.CalcSize(content).x <= width;
        }

        private static string From(string sourcePlayer, string locationName)
        {
            string from = string.IsNullOrEmpty(sourcePlayer) ? locationName : sourcePlayer;
            if (!string.IsNullOrEmpty(locationName) && locationName != from)
                from += " · " + locationName;
            return from;
        }

        private static Color KindColor(string kind)
        {
            if (kind == "got") return MarkerBlue;
            if (kind == "received") return MarkerGreen;
            return Pencil;
        }

        private void DrawWall(float width, float height)
        {
            float now = Time.realtimeSinceStartup;
            float alpha = Mathf.Clamp(Mathf.Min((now - blockedAt) / 0.16f, (blockedUntil - now) / 0.65f), 0f, 1f);
            if (alpha <= 0f) return;

            const float boxWidth = 560f;
            const float padding = 26f;
            const float gap = 12f;
            float contentWidth = boxWidth - padding * 2f;
            string title = "nuh uh!";
            string body = blockedLine ?? "";
            float titleHeight = wallTitleStyle.CalcHeight(new GUIContent(title), contentWidth);
            // Measure the body instead of guessing at a fixed label height; this is
            // what keeps long location names from being cut off at the bottom.
            float bodyHeight = wallNeedStyle.CalcHeight(new GUIContent(body), contentWidth) + 4f;
            float boxHeight = padding + titleHeight + gap + bodyHeight + padding;
            float x = (width - boxWidth) * .5f;
            float y = (height - boxHeight) * .5f;
            Rect box = new Rect(x, y, boxWidth, boxHeight);

            Color oldColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(box, panelTexture);
            DrawBorder(box, new Color(.90f, .72f, .42f), 2f);
            GUI.Label(new Rect(x + padding, y + padding, contentWidth, titleHeight + 2f), title, wallTitleStyle);
            GUI.Label(new Rect(x + padding, y + padding + titleHeight + gap, contentWidth, bodyHeight + 2f), body, wallNeedStyle);
            GUI.color = oldColor;
        }

        private void DrawCard(Rect rect, Texture2D texture)
        {
            GUI.DrawTextureWithTexCoords(rect, texture,
                new Rect(0f, 0f, rect.width / 96f, rect.height / 96f));
        }

        private void DrawBorder(Rect rect, Color color, float thickness)
        {
            if (thickness <= 0f)
            {
                Color oldFill = GUI.color;
                GUI.color = color;
                GUI.DrawTexture(rect, whiteTexture);
                GUI.color = oldFill;
                return;
            }
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), whiteTexture);
            GUI.color = old;
        }

        private void DrawTape(Rect rect, float angle)
        {
            Color oldColor = GUI.color;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, new Vector2(rect.center.x, rect.center.y));
            GUI.color = new Color(1f, 1f, 1f, oldColor.a * .9f);
            GUI.DrawTextureWithTexCoords(rect, tapeTexture,
                new Rect(0f, 0f, rect.width / 48f, rect.height / 24f));
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        private void EnsureStyles()
        {
            if (stylesReady) return;
            try
            {
                handFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Segoe Print", "Comic Sans MS", "Segoe UI" }, 18);
            }
            catch { handFont = null; }
            try
            {
                // Verdana is a common, high-legibility choice for dyslexic readers.
                uiFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Verdana", "Tahoma", "Segoe UI", "Arial" }, 16);
            }
            catch { uiFont = null; }

            panelTexture = Solid(new Color(.075f, .09f, .12f, .97f));
            toastTexture = Cardboard(new Color(.86f, .73f, .53f), 19, .055f);
            fieldTexture = Solid(new Color(.12f, .15f, .19f, 1f));
            fieldFocusTexture = Solid(new Color(.16f, .20f, .25f, 1f));
            buttonTexture = Solid(new Color(.20f, .35f, .56f, 1f));
            buttonHoverTexture = Solid(new Color(.27f, .46f, .70f, 1f));
            tapeTexture = Tape();
            whiteTexture = Solid(Color.white);

            fieldStyle = new GUIStyle(GUI.skin.textField);
            fieldStyle.font = uiFont;
            fieldStyle.fontSize = 15;
            fieldStyle.alignment = TextAnchor.MiddleLeft;
            fieldStyle.padding = new RectOffset(10, 10, 0, 0);
            fieldStyle.border = new RectOffset(0, 0, 0, 0);
            fieldStyle.normal.background = fieldTexture;
            fieldStyle.focused.background = fieldFocusTexture;
            fieldStyle.hover.background = fieldFocusTexture;
            fieldStyle.normal.textColor = new Color(.92f, .95f, .98f);
            fieldStyle.focused.textColor = Color.white;
            fieldStyle.hover.textColor = Color.white;

            buttonStyle = new GUIStyle(GUI.skin.button);
            buttonStyle.font = uiFont;
            buttonStyle.fontSize = 15;
            buttonStyle.fontStyle = FontStyle.Bold;
            buttonStyle.alignment = TextAnchor.MiddleCenter;
            buttonStyle.padding = new RectOffset(0, 0, 0, 0);
            buttonStyle.border = new RectOffset(0, 0, 0, 0);
            buttonStyle.normal.background = buttonTexture;
            buttonStyle.hover.background = buttonHoverTexture;
            buttonStyle.active.background = buttonHoverTexture;
            buttonStyle.normal.textColor = Color.white;
            buttonStyle.hover.textColor = Color.white;
            buttonStyle.active.textColor = Color.white;
            secondaryButtonStyle = new GUIStyle(buttonStyle);
            secondaryButtonStyle.normal.background = fieldTexture;
            secondaryButtonStyle.hover.background = fieldFocusTexture;
            secondaryButtonStyle.active.background = fieldFocusTexture;
            secondaryButtonStyle.normal.textColor = new Color(.85f, .89f, .94f);

            titleStyle = UI(22, new Color(.94f, .96f, .98f), true);
            titleStyle.alignment = TextAnchor.MiddleLeft;
            titleStyle.wordWrap = false;
            subtitleStyle = UI(12, new Color(.65f, .72f, .81f), true);
            subtitleStyle.alignment = TextAnchor.MiddleLeft;
            subtitleStyle.wordWrap = false;
            statusStyle = UI(12, new Color(.78f, .83f, .89f), false);
            toastKindStyle = UI(12, ToastMuted, true);
            toastKindStyle.alignment = TextAnchor.MiddleLeft;
            toastKindStyle.wordWrap = false;
            toastTimeStyle = UI(12, ToastMuted, false);
            toastTimeStyle.alignment = TextAnchor.MiddleRight;
            toastTimeStyle.wordWrap = false;
            toastTitleStyle = UI(15, Ink, true);
            toastTitleStyle.padding = new RectOffset(0, 0, 0, 0);
            toastDetailStyle = UI(12, ToastBlue, false);
            toastDetailStyle.padding = new RectOffset(0, 0, 0, 0);
            wallTitleStyle = UI(28, MarkerRed, true);
            wallTitleStyle.padding = new RectOffset(0, 0, 0, 0);
            wallNeedStyle = UI(18, ToastCream, false);
            wallNeedStyle.padding = new RectOffset(0, 0, 0, 0);
            stylesReady = true;
        }

        private GUIStyle Hand(int size, Color color, bool bold)
        {
            GUIStyle style = new GUIStyle(GUI.skin.label);
            style.font = handFont;
            style.fontSize = size;
            style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            style.normal.textColor = color;
            style.wordWrap = true;
            style.alignment = TextAnchor.MiddleLeft;
            style.clipping = TextClipping.Clip;
            return style;
        }

        private GUIStyle UI(int size, Color color, bool bold)
        {
            GUIStyle style = new GUIStyle(GUI.skin.label);
            style.font = uiFont;
            style.fontSize = size;
            style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            style.normal.textColor = color;
            style.wordWrap = true;
            style.clipping = TextClipping.Clip;
            return style;
        }

        private static Texture2D Solid(Color color)
        {
            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private static Texture2D Cardboard(Color baseColor, int seed, float flecks)
        {
            const int size = 96;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            System.Random random = new System.Random(seed);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float grain = ((float)random.NextDouble() - .5f) * .09f;
                    float fiber = Mathf.Sin(x * .55f + y * .21f) * .018f;
                    float shade = 1f + grain + fiber;
                    if (random.NextDouble() < flecks) shade -= .07f;
                    pixels[y * size + x] = new Color(
                        Mathf.Clamp01(baseColor.r * shade),
                        Mathf.Clamp01(baseColor.g * shade),
                        Mathf.Clamp01(baseColor.b * shade), 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.Apply();
            return texture;
        }

        private static Texture2D Tape()
        {
            const int width = 48, height = 24;
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            System.Random random = new System.Random(83);
            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float edgeFade = Mathf.Clamp01(Mathf.Min(y, height - 1 - y) / 3f);
                for (int x = 0; x < width; x++)
                {
                    float grain = ((float)random.NextDouble() - .5f) * .05f;
                    pixels[y * width + x] = new Color(
                        Mathf.Clamp01(.95f + grain), Mathf.Clamp01(.88f + grain),
                        Mathf.Clamp01(.65f + grain), .78f * edgeFade);
                }
            }
            texture.SetPixels(pixels);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.Apply();
            return texture;
        }

        private static Texture2D Bricks(int seed)
        {
            const int width = 96, height = 48;
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            System.Random random = new System.Random(seed);
            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                int row = y / 24;
                int offset = (row % 2) * 24;
                for (int x = 0; x < width; x++)
                {
                    int local = (x + offset) % 48;
                    bool mortar = y % 24 < 3 || local < 3;
                    float grain = ((float)random.NextDouble() - .5f) * .08f;
                    float brickTone = .92f + (((x + offset) / 48 + row) % 3) * .035f;
                    Color color = mortar
                        ? new Color(.80f, .74f, .62f)
                        : new Color(.63f * brickTone, .30f * brickTone, .23f * brickTone);
                    float shade = 1f + grain;
                    pixels[y * width + x] = new Color(
                        Mathf.Clamp01(color.r * shade), Mathf.Clamp01(color.g * shade),
                        Mathf.Clamp01(color.b * shade), 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.Apply();
            return texture;
        }
    }
}
