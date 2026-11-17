using System.Collections.Generic;
using UnityEngine;

namespace FishPunch.Samples
{
    /// <summary>
    /// The sample panels' Steam-styled look, built in code as a <see cref="GUISkin"/>: dark blue gradient panels, flat fields, green
    /// and blue action buttons, tabs with an accent underline, and a list with Join buttons.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The skin is drawn from textures made here rather than imported image files, so its colours and sizes are all in this file. It
    /// starts as a copy of the skin current when it is made, so styles it does not set keep that skin's look. Make it inside
    /// <c>OnGUI</c>, since only there is a current skin readable, and call <see cref="Destroy"/> when the panel goes.
    /// </para>
    /// <para>
    /// Beside Unity's own styles it adds the named styles <see cref="SampleGUI"/> looks for: Title, Subtitle, Caption, Section, Row,
    /// Badge, Divider, PrimaryButton, Tab, List, ListHeader, ListRow, ListName, ListDetail, ListPing and ListButton.
    /// </para>
    /// <para>
    /// It uses the skin's own font, close to the Arial fallback of the design. IMGUI has no letter spacing, no font weights between
    /// regular and bold, and no keyboard focus ring on buttons, so those parts of the design are left out.
    /// </para>
    /// </remarks>
    public sealed class SampleSkin
    {
        #region Public.
        /// <summary>
        /// The skin to draw with, or <see langword="null"/> once destroyed.
        /// </summary>
        public GUISkin Skin { get; private set; }
        #endregion

        #region Private.
        private readonly List<Texture2D> _textures = new();

        // Colours, from the design.
        private static readonly Color White = Hex(0xffffff);
        private static readonly Color Text = Hex(0xc7d5e0);
        private static readonly Color TextMuted = Hex(0x8f98a0);
        private static readonly Color TextSoft = Hex(0xb8c4cf);
        private static readonly Color Accent = Hex(0x66c0f4);
        private static readonly Color AccentText = Hex(0x8fd3f9);
        private static readonly Color PanelTop = Hex(0x1b2838);
        private static readonly Color PanelBottom = Hex(0x16202d);
        private static readonly Color Ink = Hex(0x0e141b);
        private static readonly Color Edge = Hex(0x2a475e);
        private static readonly Color ListLine = Hex(0x1d2a38);
        private static readonly Color TabFill = Hex(0x101821);
        private static readonly Color GreenTop = Hex(0x6ea721);
        private static readonly Color GreenBottom = Hex(0x4c7a16);
        private static readonly Color BlueTop = Hex(0x1d6a98);
        private static readonly Color BlueBottom = Hex(0x165579);
        private static readonly Color ListButtonFill = new(Accent.r, Accent.g, Accent.b, 0.2f);
        private static readonly Color ShadowColour = new(0f, 0f, 0f, 0.4f);

        /// <summary>
        /// How much brighter a control is under the mouse, as the design's hover filter.
        /// </summary>
        private const float HoverBrightness = 1.15f;
        /// <summary>
        /// How much darker a control is while pressed.
        /// </summary>
        private const float PressedBrightness = 0.9f;
        /// <summary>
        /// The gap between controls stacked in a panel, in pixels.
        /// </summary>
        private const int Gap = 12;
        /// <summary>
        /// The corner radius of fields and buttons, in pixels.
        /// </summary>
        private const float ControlRadius = 2f;
        /// <summary>
        /// The panel's shadow: its blur as a standard deviation, and how far down it falls, in pixels.
        /// </summary>
        private const float ShadowSigma = 12f;
        private const float ShadowDrop = 8f;
        /// <summary>
        /// The room outside a control for its shadow or focus ring, in pixels.
        /// </summary>
        private static readonly RectOffset ShadowRoom = new(32, 32, 24, 40);
        private static readonly RectOffset OutlineRoom = new(4, 4, 4, 4);
        /// <summary>
        /// The width of a frame's edge slice, and the size of its stretched middle, in pixels. The middle is tall so a gradient keeps
        /// its steps fine when stretched.
        /// </summary>
        private const int EdgeSize = 3;
        private const int MiddleWidth = 4;
        private const int MiddleHeight = 32;
        /// <summary>
        /// The distance used for a pixel in a frame's stretched middle, which stands for a point far from every edge.
        /// </summary>
        private const float FarFromEdge = 1000f;
        #endregion

        /// <summary>
        /// Makes the skin from a copy of the current one. Call it inside <c>OnGUI</c>.
        /// </summary>
        public SampleSkin()
        {
            GUISkin skin = Object.Instantiate(GUI.skin);
            skin.name = "FishPunch Sample Skin";
            skin.hideFlags = HideFlags.HideAndDontSave;

            skin.settings.cursorColor = White;
            skin.settings.selectionColor = new Color(Accent.r, Accent.g, Accent.b, 0.4f);

            skin.box = MakePanel();
            skin.label = MakeText("label", 14, Text, FontStyle.Normal, TextAnchor.UpperLeft, new RectOffset(0, 0, Gap, Gap));
            skin.label.wordWrap = true;
            skin.textField = MakeTextField();
            skin.button = MakeButton("button", BlueTop, BlueBottom);
            skin.scrollView = new GUIStyle { name = "scrollview" };
            skin.verticalScrollbar = MakeFlat("verticalscrollbar", TabFill, 8f, new RectOffset(4, 0, 0, 0));
            skin.verticalScrollbarThumb = MakeFlat("verticalscrollbarthumb", Edge, 8f, new RectOffset());

            skin.customStyles = new[]
            {
                MakeText("Title", 20, White, FontStyle.Bold, TextAnchor.MiddleCenter, new RectOffset(0, 0, Gap, Gap)),
                MakeWrapped(MakeText("Subtitle", 14, TextMuted, FontStyle.Normal, TextAnchor.MiddleCenter, new RectOffset(0, 0, Gap, Gap))),
                // The design adds 4 pixels above a caption.
                MakeText("Caption", 12, TextMuted, FontStyle.Bold, TextAnchor.MiddleCenter, new RectOffset(0, 0, Gap + 4, Gap)),
                MakeText("Section", 12, TextMuted, FontStyle.Bold, TextAnchor.MiddleLeft, new RectOffset(0, 0, Gap + 4, Gap)),
                MakeText("Row", 14, White, FontStyle.Normal, TextAnchor.MiddleLeft, new RectOffset(0, 0, Gap, Gap)),
                MakeText("Badge", 11, Accent, FontStyle.Bold, TextAnchor.MiddleRight, new RectOffset(Gap, 0, Gap, Gap)),
                MakeDivider(),
                MakeButton("PrimaryButton", GreenTop, GreenBottom),
                MakeTab(),
                MakeList(),
                MakeListLine("ListHeader", MakeText("ListHeader", 11, TextMuted, FontStyle.Bold, TextAnchor.MiddleLeft, new RectOffset()),
                    new RectOffset(12, 12, 8, 9)),
                MakeListLine("ListRow", new GUIStyle { name = "ListRow" }, new RectOffset(12, 12, 8, 9)),
                MakeCell("ListName", 14, White, TextAnchor.MiddleLeft, 0f),
                MakeCell("ListDetail", 13, TextSoft, TextAnchor.MiddleLeft, 44f),
                MakeCell("ListPing", 13, TextMuted, TextAnchor.MiddleRight, 56f),
                MakeListButton()
            };

            Skin = skin;
        }

        /// <summary>
        /// Destroys the skin and the textures it made.
        /// </summary>
        public void Destroy()
        {
            foreach (Texture2D texture in _textures)
                Object.Destroy(texture);

            _textures.Clear();

            if (Skin != null)
                Object.Destroy(Skin);

            Skin = null;
        }

        #region Styles.
        private GUIStyle MakePanel()
        {
            GUIStyle style = new() { name = "box", padding = new RectOffset(25, 25, 25, 25), margin = new RectOffset() };
            Frame frame = new() { FillTop = PanelTop, FillBottom = PanelBottom, Border = Ink, Inset = Edge, HasShadow = true };
            SetFrame(style, frame, style.normal);

            return style;
        }

        private GUIStyle MakeTextField()
        {
            GUIStyle style = MakeText("textfield", 14, White, FontStyle.Normal, TextAnchor.MiddleLeft, new RectOffset(0, 0, Gap, Gap));
            style.padding = new RectOffset(12, 12, 0, 0);
            style.fixedHeight = 40f;
            style.clipping = TextClipping.Clip;

            Frame frame = new() { FillTop = Ink, FillBottom = Ink, Border = Edge, Radius = ControlRadius, HasOutlineRoom = true };
            SetFrame(style, frame, style.normal, style.hover);

            frame.HasOutline = true;
            SetFrame(style, frame, style.focused, style.active, style.onFocused);

            return style;
        }

        private GUIStyle MakeButton(string name, Color top, Color bottom)
        {
            GUIStyle style = MakeText(name, 14, White, FontStyle.Bold, TextAnchor.MiddleCenter, new RectOffset(0, 0, Gap, Gap));
            style.fixedHeight = 44f;
            style.padding = new RectOffset(16, 16, 0, 0);
            SetPressableFrames(style, new Frame { FillTop = top, FillBottom = bottom, Radius = ControlRadius }, style.normal, style.hover, style.active);

            return style;
        }

        private GUIStyle MakeTab()
        {
            GUIStyle style = MakeText("Tab", 13, TextSoft, FontStyle.Bold, TextAnchor.MiddleCenter, new RectOffset(0, 0, Gap, Gap));
            style.fixedHeight = 36f;
            style.padding = new RectOffset(8, 8, 0, 0);
            style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = White;

            SetPressableFrames(style, new Frame { FillTop = TabFill, FillBottom = TabFill, Radius = ControlRadius },
                style.normal, style.hover, style.active);
            SetPressableFrames(style, new Frame { FillTop = Edge, FillBottom = Edge, BottomAccent = Accent, Radius = ControlRadius },
                style.onNormal, style.onHover, style.onActive);

            return style;
        }

        private GUIStyle MakeDivider()
        {
            // A dark line over a light one, with the design's 6 pixels either side on top of the gap.
            Texture2D texture = MakeTexture(1, 2, (_, row) => row == 0 ? Ink : Edge);
            GUIStyle style = new()
            {
                name = "Divider",
                fixedHeight = 2f,
                stretchWidth = true,
                margin = new RectOffset(0, 0, Gap + 6, Gap + 6)
            };
            style.normal.background = texture;

            return style;
        }

        private GUIStyle MakeList()
        {
            // The design adds 4 pixels above the list.
            GUIStyle style = new() { name = "List", padding = new RectOffset(1, 1, 1, 1), margin = new RectOffset(0, 0, Gap + 4, Gap) };
            SetFrame(style, new Frame { FillTop = Ink, FillBottom = Ink, Border = ListLine }, style.normal);

            return style;
        }

        /// <summary>
        /// Gives a list's header or row its line along the bottom.
        /// </summary>
        private GUIStyle MakeListLine(string name, GUIStyle style, RectOffset padding)
        {
            style.name = name;
            style.padding = padding;
            style.margin = new RectOffset();
            SetFrame(style, new Frame { BottomLine = ListLine }, style.normal);

            return style;
        }

        private static GUIStyle MakeCell(string name, int fontSize, Color colour, TextAnchor alignment, float width)
        {
            // Cells sit 12 pixels apart, and as tall as the row's button so their text centres on it.
            GUIStyle style = MakeText(name, fontSize, colour, FontStyle.Normal, alignment, new RectOffset(Gap, Gap, 0, 0));
            style.fixedHeight = 28f;
            style.fixedWidth = width;
            style.clipping = TextClipping.Clip;

            return style;
        }

        private GUIStyle MakeListButton()
        {
            GUIStyle style = MakeText("ListButton", 12, AccentText, FontStyle.Bold, TextAnchor.MiddleCenter, new RectOffset(Gap, Gap, 0, 0));
            style.fixedHeight = 28f;
            style.padding = new RectOffset(12, 12, 0, 0);
            style.stretchWidth = false;
            style.hover.textColor = Brighten(AccentText, HoverBrightness);
            SetPressableFrames(style, new Frame { FillTop = ListButtonFill, FillBottom = ListButtonFill, Radius = ControlRadius },
                style.normal, style.hover, style.active);

            return style;
        }

        private GUIStyle MakeFlat(string name, Color colour, float width, RectOffset margin)
        {
            GUIStyle style = new() { name = name, fixedWidth = width, stretchHeight = true, margin = margin };
            style.normal.background = MakeTexture(1, 1, (_, _) => colour);

            return style;
        }

        private static GUIStyle MakeText(string name, int fontSize, Color colour, FontStyle fontStyle, TextAnchor alignment, RectOffset margin)
        {
            GUIStyle style = new() { name = name, fontSize = fontSize, fontStyle = fontStyle, alignment = alignment, margin = margin };

            foreach (GUIStyleState state in States(style))
                state.textColor = colour;

            return style;
        }

        private static GUIStyle MakeWrapped(GUIStyle style)
        {
            style.wordWrap = true;

            return style;
        }

        private static IEnumerable<GUIStyleState> States(GUIStyle style)
        {
            yield return style.normal;
            yield return style.hover;
            yield return style.active;
            yield return style.focused;
            yield return style.onNormal;
            yield return style.onHover;
            yield return style.onActive;
            yield return style.onFocused;
        }
        #endregion

        #region Frames.
        /// <summary>
        /// The look of a rectangle a style draws: a vertical gradient with optional lines, rounding, shadow and focus ring.
        /// </summary>
        /// <remarks>A clear colour leaves its part out.</remarks>
        private struct Frame
        {
            public Color FillTop;
            public Color FillBottom;
            /// <summary>A 1 pixel line around the outside.</summary>
            public Color Border;
            /// <summary>A 1 pixel line just inside the border.</summary>
            public Color Inset;
            /// <summary>A 1 pixel line along the bottom.</summary>
            public Color BottomLine;
            /// <summary>A 2 pixel line along the bottom.</summary>
            public Color BottomAccent;
            public float Radius;
            public bool HasShadow;
            /// <summary>Leaves room outside for a focus ring, so focused and unfocused states share one layout.</summary>
            public bool HasOutlineRoom;
            /// <summary>Draws a 2 pixel white ring, 2 pixels outside.</summary>
            public bool HasOutline;

            public readonly Frame Brightened(float factor)
            {
                Frame frame = this;
                frame.FillTop = Brighten(FillTop, factor);
                frame.FillBottom = Brighten(FillBottom, factor);
                frame.Border = Brighten(Border, factor);
                frame.Inset = Brighten(Inset, factor);
                frame.BottomLine = Brighten(BottomLine, factor);
                frame.BottomAccent = Brighten(BottomAccent, factor);

                return frame;
            }

            public readonly RectOffset Room => HasShadow ? ShadowRoom : HasOutlineRoom ? OutlineRoom : new RectOffset();
        }

        /// <summary>
        /// Gives a style's normal, hover and pressed states a frame, brighter under the mouse and darker when pressed.
        /// </summary>
        private void SetPressableFrames(GUIStyle style, Frame frame, GUIStyleState normal, GUIStyleState hover, GUIStyleState pressed)
        {
            SetFrame(style, frame, normal);
            SetFrame(style, frame.Brightened(HoverBrightness), hover);
            SetFrame(style, frame.Brightened(PressedBrightness), pressed);
        }

        /// <summary>
        /// Draws a frame into a texture and gives it to each state, with the style's border and overflow set to fit it.
        /// </summary>
        private void SetFrame(GUIStyle style, Frame frame, params GUIStyleState[] states)
        {
            RectOffset room = frame.Room;
            Texture2D texture = MakeFrameTexture(frame, room);

            foreach (GUIStyleState state in states)
                state.background = texture;

            // The room outside draws past the control's rect, so it does not push the layout.
            style.overflow = room;
            style.border = new RectOffset(room.left + EdgeSize, room.right + EdgeSize, room.top + EdgeSize, room.bottom + EdgeSize);
        }

        private Texture2D MakeFrameTexture(Frame frame, RectOffset room)
        {
            int width = room.left + EdgeSize * 2 + MiddleWidth + room.right;
            int height = room.top + EdgeSize * 2 + MiddleHeight + room.bottom;
            float innerHeight = EdgeSize * 2 + MiddleHeight;

            return MakeTexture(width, height, (column, row) =>
            {
                // Each pixel is placed by its distance from its nearest edge, positive inside, as the texture is sliced and the
                // middle stretched: a pixel in the middle stands for one far from every edge.
                float x = EdgeDistance(column, room.left, MiddleWidth, out _);
                float y = EdgeDistance(row, room.top, MiddleHeight, out bool isBottom);
                Color colour = Color.clear;

                if (frame.HasShadow)
                {
                    float shadowY = y + (isBottom ? ShadowDrop : -ShadowDrop);
                    colour = ShadowColour;
                    colour.a *= Coverage(x) * Coverage(shadowY);
                }

                if (frame.HasOutline && (x < 0f || y < 0f))
                {
                    float outside = -Mathf.Min(x, y);

                    if (outside > 2f && outside <= 4f)
                        colour = White;
                }

                if (x < 0f || y < 0f)
                    return colour;

                Color inside = FrameColour(frame, x, y, isBottom, (row - room.top + 0.5f) / innerHeight);
                inside.a *= CornerCoverage(frame.Radius, x, y);

                return Over(inside, colour);
            });
        }

        private static Color FrameColour(Frame frame, float x, float y, bool isBottom, float depth)
        {
            float ring = Mathf.Min(x, y);
            bool hasBorder = frame.Border.a > 0f;

            if (hasBorder && ring < 1f)
                return frame.Border;

            if (frame.BottomAccent.a > 0f && isBottom && y < 2f)
                return frame.BottomAccent;

            if (frame.BottomLine.a > 0f && isBottom && y < 1f)
                return frame.BottomLine;

            if (frame.Inset.a > 0f && ring < (hasBorder ? 2f : 1f))
                return frame.Inset;

            return Color.Lerp(frame.FillTop, frame.FillBottom, Mathf.Clamp01(depth));
        }

        /// <summary>
        /// The distance from a pixel's centre to the frame's nearest edge along one axis, positive inside the frame.
        /// </summary>
        private static float EdgeDistance(int index, int roomStart, int middle, out bool isEnd)
        {
            float centre = index + 0.5f;
            float frameEnd = roomStart + EdgeSize * 2 + middle;
            isEnd = false;

            if (index < roomStart + EdgeSize)
                return centre - roomStart;

            if (index >= roomStart + EdgeSize + middle)
            {
                isEnd = true;

                return frameEnd - centre;
            }

            return FarFromEdge;
        }

        /// <summary>
        /// How much of a blurred edge covers a point at this distance inside it.
        /// </summary>
        private static float Coverage(float distance) => distance >= FarFromEdge ? 1f : 0.5f * (1f + Erf(distance / (ShadowSigma * Mathf.Sqrt(2f))));

        private static float CornerCoverage(float radius, float x, float y)
        {
            if (radius <= 0f || x >= radius || y >= radius)
                return 1f;

            float distance = Mathf.Sqrt((radius - x) * (radius - x) + (radius - y) * (radius - y));

            return Mathf.Clamp01(radius - distance + 0.5f);
        }

        /// <summary>
        /// The error function, to within 1.5e-7 (Abramowitz and Stegun 7.1.26).
        /// </summary>
        private static float Erf(float value)
        {
            float sign = Mathf.Sign(value);
            value = Mathf.Abs(value);
            float t = 1f / (1f + 0.3275911f * value);
            float polynomial = ((((1.061405429f * t - 1.453152027f) * t + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t;

            return sign * (1f - polynomial * Mathf.Exp(-value * value));
        }
        #endregion

        #region Textures and colours.
        /// <summary>
        /// Makes a texture from a colour per pixel, counting rows from the top.
        /// </summary>
        private Texture2D MakeTexture(int width, int height, System.Func<int, int, Color> pixel)
        {
            Texture2D texture = new(width, height, TextureFormat.RGBA32, false)
            {
                name = "FishPunch Sample Skin",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Color[] pixels = new Color[width * height];

            for (int row = 0; row < height; row++)
            {
                for (int column = 0; column < width; column++)
                    pixels[(height - 1 - row) * width + column] = pixel(column, row);
            }

            texture.SetPixels(pixels);
            texture.Apply(false, true);
            _textures.Add(texture);

            return texture;
        }

        private static Color Hex(int rgb) => new(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);

        private static Color Brighten(Color colour, float factor) =>
            new(Mathf.Clamp01(colour.r * factor), Mathf.Clamp01(colour.g * factor), Mathf.Clamp01(colour.b * factor), colour.a);

        /// <summary>
        /// Lays one colour over another.
        /// </summary>
        private static Color Over(Color top, Color bottom)
        {
            float alpha = top.a + bottom.a * (1f - top.a);

            if (alpha <= 0f)
                return Color.clear;

            Color colour = (top * top.a + bottom * bottom.a * (1f - top.a)) / alpha;
            colour.a = alpha;

            return colour;
        }
        #endregion
    }
}
