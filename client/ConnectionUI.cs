using System;
using System.Collections.Generic;
using UnityEngine;

namespace ConbunnArchipelago
{
    /// <summary>
    /// A connection panel that looks like it was taped together on a kitchen table.
    /// Also owns the notification feed: each check says what got picked up and what
    /// showed up because of it, with a time and a soft fade-out.
    /// </summary>
    public sealed class ConnectionUI : MonoBehaviour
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
        public string Status = "sitting here, ready when you are.";

        private const int MaxPending = 120;
        private const int MaxVisible = 4;
        private const float ToastLifetime = 7f;
        private const float ToastFadeIn = 0.18f;
        private const float ToastFadeOut = 0.9f;
        private const float AwardHold = 0.45f;

        private static readonly Color Ink = new Color(.20f, .13f, .09f);
        private static readonly Color Pencil = new Color(.42f, .35f, .27f);
        private static readonly Color MarkerRed = new Color(.68f, .24f, .19f);
        private static readonly Color MarkerBlue = new Color(.20f, .38f, .48f);

        private readonly object toastLock = new object();
        private readonly Queue<ToastNote> pending = new Queue<ToastNote>();
        private readonly List<ToastNote> visible = new List<ToastNote>();
        private readonly List<WaitingAward> waitingAwards = new List<WaitingAward>();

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
        private Texture2D panelTexture;
        private Texture2D toastTexture;
        private Texture2D paperTexture;
        private Texture2D fieldTexture;
        private Texture2D buttonTexture;
        private Texture2D buttonHoverTexture;
        private Texture2D tapeTexture;
        private Texture2D brickTexture;
        private Texture2D whiteTexture;
        private GUIStyle fieldStyle;
        private GUIStyle buttonStyle;
        private GUIStyle secondaryButtonStyle;
        private GUIStyle titleStyle;
        private GUIStyle subtitleStyle;
        private GUIStyle labelStyle;
        private GUIStyle statusStyle;
        private GUIStyle toastKindStyle;
        private GUIStyle toastTimeStyle;
        private GUIStyle toastTitleStyle;
        private GUIStyle toastDetailStyle;
        private GUIStyle wallTitleStyle;
        private GUIStyle wallLineStyle;
        private GUIStyle wallNeedStyle;
        private GUIStyle wallFootStyle;

        private sealed class ToastNote
        {
            public string Time;
            public string Kind;
            public string Title;
            public string Detail;
            public long CheckLocationId;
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

        /// <summary>Queue a small note. Safe to call from a network callback.</summary>
        public void Toast(string title, string message)
        {
            Enqueue(new ToastNote { Time = Clock(), Kind = "note", Title = title ?? "", Detail = message ?? "" });
        }

        /// <summary>The server confirmed one of our checks.</summary>
        public void CheckPicked(long locationId, string checkName)
        {
            if (!PairChecks)
            {
                Enqueue(new ToastNote { Time = Clock(), Kind = "picked up", Title = checkName, CheckLocationId = locationId });
                return;
            }
            string detail = null;
            for (int i = waitingAwards.Count - 1; i >= 0; i--)
            {
                if (waitingAwards[i].LocationId != locationId) continue;
                detail = "got " + waitingAwards[i].Item;
                waitingAwards.RemoveAt(i);
                break;
            }
            for (int i = 0; i < visible.Count; i++)
            {
                if (visible[i].CheckLocationId != locationId || !string.IsNullOrEmpty(visible[i].Detail)) continue;
                if (detail != null) visible[i].Detail = detail;
                return;
            }
            Enqueue(new ToastNote
            {
                Time = Clock(), Kind = "picked up", Title = checkName,
                Detail = detail, CheckLocationId = locationId
            });
        }

        /// <summary>An item arrived. It waits a moment in case the matching check is right behind it.</summary>
        public void AwardArrived(long locationId, string itemName, string sourcePlayer, string locationName)
        {
            if (!PairChecks)
            {
                Enqueue(new ToastNote { Time = Clock(), Kind = "got", Title = itemName, Detail = From(sourcePlayer, locationName) });
                return;
            }
            for (int i = 0; i < visible.Count; i++)
            {
                if (visible[i].CheckLocationId != locationId || !string.IsNullOrEmpty(visible[i].Detail)) continue;
                visible[i].Detail = "got " + itemName;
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
                ShowPanel = !ShowPanel;

            if (ShowPanel)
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
                Enqueue(new ToastNote { Time = award.Time, Kind = "got", Title = award.Item,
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
            DestroyTexture(paperTexture);
            DestroyTexture(fieldTexture);
            DestroyTexture(buttonTexture);
            DestroyTexture(buttonHoverTexture);
            DestroyTexture(tapeTexture);
            DestroyTexture(brickTexture);
            DestroyTexture(whiteTexture);
            if (handFont != null) Destroy(handFont);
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
            if (!ShowPanel && visible.Count == 0 && !wallUp) return;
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
                DrawToasts(width);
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
            const float cardWidth = 500f;
            const float cardHeight = 556f;
            float x = (width - cardWidth) * .5f;
            float y = (height - cardHeight) * .5f;
            float left = x + 36f;
            const float fieldWidth = 428f;

            GUI.color = Color.white;
            DrawCard(new Rect(x, y, cardWidth, cardHeight), panelTexture);
            DrawBorder(new Rect(x, y, cardWidth, cardHeight), Ink, 2f);
            DrawTape(new Rect(x + 42, y - 12, 112, 26), -8f);
            DrawTape(new Rect(x + cardWidth - 158, y - 10, 104, 24), 7f);

            GUI.Label(new Rect(left, y + 22, fieldWidth, 18), "conbunn cardboard  ·  snail version", subtitleStyle);
            GUI.Label(new Rect(left, y + 42, fieldWidth, 52), "archipelago clubhouse", titleStyle);
            GUI.Label(new Rect(left, y + 96, fieldWidth, 42), "plug in. the cardboard gods sort out the rest.", labelStyle);

            GUI.Label(new Rect(left, y + 146, fieldWidth, 20), "server (wherever it lives)", subtitleStyle);
            GUI.SetNextControlName("ap-address");
            Address = GUI.TextField(new Rect(left, y + 168, fieldWidth, 44), Address ?? "", fieldStyle);

            GUI.Label(new Rect(left, y + 220, fieldWidth, 20), "slot name (who you are)", subtitleStyle);
            GUI.SetNextControlName("ap-slot");
            Slot = GUI.TextField(new Rect(left, y + 242, fieldWidth, 44), Slot ?? "", fieldStyle);

            GUI.Label(new Rect(left, y + 294, fieldWidth, 20), "password (only if the host is fussy)", subtitleStyle);
            GUI.SetNextControlName("ap-password");
            Password = GUI.PasswordField(new Rect(left, y + 316, fieldWidth, 44), Password ?? "", '•', fieldStyle);

            Rect note = new Rect(left, y + 372, fieldWidth, 58);
            DrawCard(note, paperTexture);
            DrawBorder(note, new Color(.62f, .53f, .40f), 1f);
            GUI.Label(new Rect(note.x + 12, note.y + 8, note.width - 24, note.height - 12), Status ?? "", statusStyle);

            bool previousEnabled = GUI.enabled;
            try
            {
                if (GUI.Button(new Rect(left, y + 442, 262, 48),
                        Connected ? "unplug" : (Connecting ? "never mind" : "plug me in"), buttonStyle))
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
            if (GUI.Button(new Rect(left + 274, y + 442, 154, 48), "close (F8)", secondaryButtonStyle))
                ShowPanel = false;
            GUI.Label(new Rect(left, y + 506, fieldWidth, 20), "F8 opens this again. no rush.", subtitleStyle);
        }

        private void DrawToasts(float width)
        {
            const float toastWidth = 420f;
            const float toastHeight = 118f;
            float x = width - toastWidth - 22f;
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < visible.Count; i++)
            {
                ToastNote note = visible[i];
                float alpha = Mathf.Clamp(Mathf.Min((now - note.CreatedAt) / ToastFadeIn,
                    (note.ExpiresAt - now) / ToastFadeOut), 0f, 1f);
                if (alpha <= 0f) continue;
                float y = 22f + i * (toastHeight + 9f) - (1f - alpha) * 6f;
                Rect rect = new Rect(x, y, toastWidth, toastHeight);
                Color oldColor = GUI.color;
                Matrix4x4 oldMatrix = GUI.matrix;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUIUtility.RotateAroundPivot(i % 2 == 0 ? 0.45f : -0.35f, new Vector2(rect.center.x, rect.center.y));

                DrawCard(rect, toastTexture);
                DrawBorder(rect, Ink, 2f);
                DrawTape(new Rect(rect.x + rect.width * .5f - 48f, rect.y - 10f, 96f, 22f), i % 2 == 0 ? -2f : 3f);
                DrawBorder(new Rect(rect.x + 11f, rect.y + 13f, 6f, rect.height - 26f), KindColor(note.Kind), 0f);

                GUI.Label(new Rect(rect.x + 24f, rect.y + 9f, 240f, 18f), note.Kind ?? "", toastKindStyle);
                GUI.Label(new Rect(rect.x + rect.width - 92f, rect.y + 9f, 72f, 18f), note.Time ?? "", toastTimeStyle);
                GUI.Label(new Rect(rect.x + 24f, rect.y + 26f, rect.width - 48f, 48f), note.Title ?? "", toastTitleStyle);
                if (!string.IsNullOrEmpty(note.Detail))
                    GUI.Label(new Rect(rect.x + 24f, rect.y + 76f, rect.width - 48f, 34f), note.Detail, toastDetailStyle);

                GUI.matrix = oldMatrix;
                GUI.color = oldColor;
            }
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
            if (kind == "picked up") return MarkerRed;
            if (kind == "got") return MarkerBlue;
            return Pencil;
        }

        private void DrawWall(float width, float height)
        {
            float now = Time.realtimeSinceStartup;
            float alpha = Mathf.Clamp(Mathf.Min((now - blockedAt) / 0.16f, (blockedUntil - now) / 0.65f), 0f, 1f);
            if (alpha <= 0f) return;
            const float wallWidth = 720f;
            const float wallHeight = 300f;
            float x = (width - wallWidth) * .5f;
            float y = height * .30f;
            Rect wall = new Rect(x, y, wallWidth, wallHeight);
            Color oldColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            GUI.DrawTextureWithTexCoords(wall, brickTexture,
                new Rect(0f, 0f, wall.width / 96f, wall.height / 48f));
            DrawBorder(wall, new Color(.22f, .13f, .10f), 3f);

            Rect sign = new Rect(x + 80f, y + 48f, wallWidth - 160f, 198f);
            Matrix4x4 oldMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(-1.4f, new Vector2(sign.center.x, sign.center.y));
            DrawCard(sign, toastTexture);
            DrawBorder(sign, Ink, 2f);
            DrawTape(new Rect(sign.x + 34f, sign.y - 10f, 96f, 24f), -8f);
            DrawTape(new Rect(sign.x + sign.width - 130f, sign.y - 9f, 96f, 24f), 7f);
            GUI.Label(new Rect(sign.x + 26f, sign.y + 10f, sign.width - 52f, 66f), "nuh uh!", wallTitleStyle);
            GUI.Label(new Rect(sign.x + 26f, sign.y + 76f, sign.width - 52f, 28f), "this way's taped shut for now.", wallLineStyle);
            GUI.Label(new Rect(sign.x + 26f, sign.y + 104f, sign.width - 52f, 48f), blockedLine ?? "", wallNeedStyle);
            GUI.Label(new Rect(sign.x + 26f, sign.y + 156f, sign.width - 52f, 26f), "go poke around — it's out there somewhere.", wallFootStyle);
            GUI.matrix = oldMatrix;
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

            panelTexture = Cardboard(new Color(.79f, .64f, .45f), 7, .075f);
            toastTexture = Cardboard(new Color(.86f, .73f, .53f), 19, .055f);
            paperTexture = Cardboard(new Color(.96f, .92f, .81f), 31, .025f);
            fieldTexture = Cardboard(new Color(.97f, .93f, .82f), 43, .018f);
            buttonTexture = Scrap(new Color(.88f, .74f, .52f), 53);
            buttonHoverTexture = Scrap(new Color(.96f, .83f, .61f), 59);
            tapeTexture = Tape();
            brickTexture = Bricks(71);
            whiteTexture = Solid(Color.white);

            fieldStyle = new GUIStyle(GUI.skin.textField);
            fieldStyle.font = handFont;
            fieldStyle.fontSize = 18;
            fieldStyle.padding = new RectOffset(12, 12, 11, 8);
            fieldStyle.border = new RectOffset(0, 0, 0, 0);
            fieldStyle.normal.background = fieldTexture;
            fieldStyle.focused.background = fieldTexture;
            fieldStyle.hover.background = fieldTexture;
            fieldStyle.normal.textColor = Ink;
            fieldStyle.focused.textColor = Ink;
            fieldStyle.hover.textColor = Ink;

            buttonStyle = new GUIStyle(GUI.skin.button);
            buttonStyle.font = handFont;
            buttonStyle.fontSize = 20;
            buttonStyle.fontStyle = FontStyle.Bold;
            buttonStyle.border = new RectOffset(0, 0, 0, 0);
            buttonStyle.normal.background = buttonTexture;
            buttonStyle.hover.background = buttonHoverTexture;
            buttonStyle.active.background = buttonHoverTexture;
            buttonStyle.normal.textColor = Ink;
            buttonStyle.hover.textColor = Ink;
            buttonStyle.active.textColor = Ink;
            secondaryButtonStyle = new GUIStyle(buttonStyle);
            secondaryButtonStyle.fontSize = 17;

            titleStyle = Hand(36, Ink, true);
            subtitleStyle = Hand(12, Pencil, false);
            labelStyle = Hand(16, Ink, false);
            statusStyle = Hand(13, Ink, false);
            toastKindStyle = Hand(12, Pencil, false);
            toastTimeStyle = Hand(12, Pencil, false);
            toastTitleStyle = Hand(20, Ink, true);
            toastDetailStyle = Hand(16, MarkerBlue, true);
            wallTitleStyle = Hand(54, MarkerRed, true);
            wallLineStyle = Hand(17, Pencil, false);
            wallNeedStyle = Hand(20, Ink, true);
            wallFootStyle = Hand(14, Pencil, false);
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

        private static Texture2D Scrap(Color fill, int seed)
        {
            const int width = 96, height = 48;
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            System.Random random = new System.Random(seed);
            Color edge = new Color(.46f, .33f, .21f);
            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool border = x < 3 || y < 3 || x >= width - 3 || y >= height - 3;
                    float grain = ((float)random.NextDouble() - .5f) * .07f;
                    Color color = border ? edge : fill;
                    float shade = 1f + grain;
                    pixels[y * width + x] = new Color(
                        Mathf.Clamp01(color.r * shade), Mathf.Clamp01(color.g * shade),
                        Mathf.Clamp01(color.b * shade), 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.wrapMode = TextureWrapMode.Clamp;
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
