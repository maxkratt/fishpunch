using UnityEngine;

namespace FishPunch.Samples
{
    /// <summary>
    /// The few drawing helpers the sample panels share, so each panel's own code stays about Steam and FishNet rather than layout.
    /// </summary>
    /// <remarks>
    /// Everything else a panel draws is a plain <see cref="GUILayout"/> call, which the panel's skin styles. A skin without the named
    /// styles used here draws each element in its plain form instead.
    /// </remarks>
    public static class SampleGUI
    {
        /// <summary>
        /// The skin style a panel's title draws with.
        /// </summary>
        private const string TitleStyleName = "Title";
        /// <summary>
        /// The skin style a section heading's text draws with.
        /// </summary>
        private const string SectionStyleName = "Section";
        /// <summary>
        /// The skin style of the divider left of a section heading.
        /// </summary>
        private const string DividerLeftStyleName = "DividerLeft";
        /// <summary>
        /// The skin style of the divider right of a section heading.
        /// </summary>
        private const string DividerRightStyleName = "DividerRight";
        /// <summary>
        /// The skin style a row's or a field's label draws with, left aligned.
        /// </summary>
        private const string RowStyleName = "Row";
        /// <summary>
        /// The skin style a row's badge draws with.
        /// </summary>
        private const string BadgeStyleName = "Badge";
        /// <summary>
        /// The skin style a panel's subtitle draws with.
        /// </summary>
        private const string SubtitleStyleName = "Subtitle";
        /// <summary>
        /// The skin style of a caption over a field.
        /// </summary>
        private const string CaptionStyleName = "Caption";
        /// <summary>
        /// The skin style of a line between parts of a panel.
        /// </summary>
        private const string DividerStyleName = "Divider";
        /// <summary>
        /// The skin style of a panel's main action button.
        /// </summary>
        private const string PrimaryButtonStyleName = "PrimaryButton";
        /// <summary>
        /// The skin style of one tab in a row of tabs.
        /// </summary>
        private const string TabStyleName = "Tab";
        /// <summary>
        /// The skin styles of a list: its frame, its header, each row, and the cells and button in a row.
        /// </summary>
        private const string ListStyleName = "List";
        private const string ListHeaderStyleName = "ListHeader";
        private const string ListRowStyleName = "ListRow";
        private const string ListNameStyleName = "ListName";
        private const string ListDetailStyleName = "ListDetail";
        private const string ListPingStyleName = "ListPing";
        private const string ListButtonStyleName = "ListButton";
        /// <summary>
        /// The distance of a panel from the screen's top left corner, in pixels.
        /// </summary>
        private const float PanelInset = 16f;
        /// <summary>
        /// The room right of a panel kept inside its drawing area, so a skin's shadow there is not cut off, in pixels.
        /// </summary>
        private const float PanelShadowRoom = 40f;
        /// <summary>
        /// The gap between two tabs, in pixels.
        /// </summary>
        private const float TabGap = 6f;
        /// <summary>
        /// The most rows a list shows before it scrolls.
        /// </summary>
        private const int ListVisibleRows = 6;
        /// <summary>
        /// The widths of a list row's detail and ping cells in a skin without the list styles, in pixels.
        /// </summary>
        private const float PlainListDetailWidth = 50f;
        private const float PlainListPingWidth = 60f;
        /// <summary>
        /// The height of a row holding a button or a text field, in pixels, so its label and avatar centre on the control.
        /// </summary>
        private const float ControlRowHeight = 38f;
        /// <summary>
        /// The height of a row without a control, in pixels.
        /// </summary>
        private const float PlainRowHeight = 30f;
        /// <summary>
        /// The side of an avatar drawn in a row, in pixels.
        /// </summary>
        private const float AvatarSize = 24f;
        /// <summary>
        /// The width of a field's label, in pixels.
        /// </summary>
        private const float FieldLabelWidth = 120f;
        /// <summary>
        /// The width of a row's button, in pixels.
        /// </summary>
        private const float RowButtonWidth = 90f;

        /// <summary>
        /// Starts a panel at the screen's top left: sets the skin, opens the panel's box and draws its title. Close it with
        /// <see cref="EndPanel"/>.
        /// </summary>
        /// <param name="guiSkin">The skin the panel draws with, or <see langword="null"/> to keep the current one.</param>
        /// <param name="width">The panel's width, in pixels.</param>
        /// <param name="title">The panel's title.</param>
        public static void BeginPanel(GUISkin guiSkin, float width, string title)
        {
            // A null skin keeps whatever skin is current, Unity's own by default.
            if (guiSkin != null)
                GUI.skin = guiSkin;

            // The area starts at the corner and the panel is inset within it, as the area clips what is drawn outside it, and a
            // skin's shadow falls outside the panel.
            GUILayout.BeginArea(new(0f, 0f, PanelInset + width + PanelShadowRoom, Screen.height));
            GUILayout.BeginHorizontal();
            GUILayout.Space(PanelInset);
            GUILayout.BeginVertical();
            GUILayout.Space(PanelInset);
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(width));
            GUILayout.Label(title, Style(TitleStyleName, GUI.skin.label));
        }

        /// <summary>
        /// Closes the panel <see cref="BeginPanel"/> opened.
        /// </summary>
        public static void EndPanel()
        {
            GUILayout.EndVertical();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        /// <summary>
        /// Draws a line of quieter text under a panel's title, such as its status.
        /// </summary>
        /// <param name="text">The text.</param>
        public static void Subtitle(string text) => GUILayout.Label(text, Style(SubtitleStyleName, GUI.skin.label));

        /// <summary>
        /// Draws a small heading over the field below it.
        /// </summary>
        /// <param name="text">The caption, written as it should show. The sample skin draws captions in capitals.</param>
        public static void Caption(string text) => GUILayout.Label(text, Style(CaptionStyleName, GUI.skin.label));

        /// <summary>
        /// Draws a line between two parts of a panel. A skin without a divider style draws nothing.
        /// </summary>
        public static void Divider()
        {
            if (GUI.skin.FindStyle(DividerStyleName) is GUIStyle dividerStyle)
                GUILayout.Box(GUIContent.none, dividerStyle);
        }

        /// <summary>
        /// Draws a panel's main action, which the sample skin draws in green.
        /// </summary>
        /// <param name="text">The button's text.</param>
        /// <returns><see langword="true"/> when the button was clicked this pass.</returns>
        public static bool PrimaryButton(string text) => GUILayout.Button(text, Style(PrimaryButtonStyleName, GUI.skin.button));

        /// <summary>
        /// Draws a row of equal tabs, one of them selected.
        /// </summary>
        /// <param name="selected">The index of the selected tab.</param>
        /// <param name="names">Each tab's text.</param>
        /// <returns>The index of the selected tab after this pass.</returns>
        public static int Tabs(int selected, string[] names)
        {
            if (GUI.skin.FindStyle(TabStyleName) is not GUIStyle tabStyle)
                return GUILayout.Toolbar(selected, names);

            GUILayout.BeginHorizontal();

            for (int i = 0; i < names.Length; i++)
            {
                if (i > 0)
                    GUILayout.Space(TabGap);

                // A zero minimum gives every tab the same share of the row, whatever its text.
                if (GUILayout.Toggle(i == selected, names[i], tabStyle, GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true)))
                    selected = i;
            }

            GUILayout.EndHorizontal();

            return selected;
        }

        /// <summary>
        /// Opens a framed list with a header, which scrolls once it holds more rows than fit. Draw its rows with
        /// <see cref="ListRow"/> and close it with <see cref="EndList"/>.
        /// </summary>
        /// <param name="header">The header's text, such as how many rows follow.</param>
        /// <param name="rowCount">How many rows follow, which sets the list's height.</param>
        /// <param name="scrollPosition">The list's scroll position, kept by the caller between passes.</param>
        /// <returns>The scroll position after this pass.</returns>
        public static Vector2 BeginList(string header, int rowCount, Vector2 scrollPosition)
        {
            GUIStyle rowStyle = Style(ListRowStyleName, GUIStyle.none);
            GUIStyle buttonStyle = Style(ListButtonStyleName, GUI.skin.button);
            float buttonHeight = buttonStyle.fixedHeight > 0f ? buttonStyle.fixedHeight : buttonStyle.CalcHeight(GUIContent.none, 0f);
            float rowHeight = rowStyle.padding.vertical + buttonHeight + buttonStyle.margin.vertical;

            GUILayout.BeginVertical(Style(ListStyleName, GUI.skin.box));
            GUILayout.Label(header, Style(ListHeaderStyleName, GUI.skin.label));

            return GUILayout.BeginScrollView(scrollPosition, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none,
                GUILayout.Height(rowHeight * Mathf.Min(rowCount, ListVisibleRows)));
        }

        /// <summary>
        /// Draws one row of a list: a name, a detail such as a player count, a ping, and a button on the right.
        /// </summary>
        /// <param name="name">The row's name.</param>
        /// <param name="detail">A short detail beside the name.</param>
        /// <param name="ping">The ping, written out.</param>
        /// <param name="buttonText">The button's text.</param>
        /// <returns><see langword="true"/> when the row's button was clicked this pass.</returns>
        public static bool ListRow(string name, string detail, string ping, string buttonText)
        {
            GUIStyle detailStyle = GUI.skin.FindStyle(ListDetailStyleName);
            GUIStyle pingStyle = GUI.skin.FindStyle(ListPingStyleName);

            GUILayout.BeginHorizontal(Style(ListRowStyleName, GUIStyle.none));
            GUILayout.Label(name, Style(ListNameStyleName, GUI.skin.label), GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));

            if (detailStyle is not null)
                GUILayout.Label(detail, detailStyle);
            else
                GUILayout.Label(detail, GUILayout.Width(PlainListDetailWidth));

            if (pingStyle is not null)
                GUILayout.Label(ping, pingStyle);
            else
                GUILayout.Label(ping, GUILayout.Width(PlainListPingWidth));

            bool isClicked = GUILayout.Button(buttonText, Style(ListButtonStyleName, GUI.skin.button));
            GUILayout.EndHorizontal();

            return isClicked;
        }

        /// <summary>
        /// Closes the list <see cref="BeginList"/> opened.
        /// </summary>
        public static void EndList()
        {
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        /// <summary>
        /// Draws a section heading between two dividers.
        /// </summary>
        /// <param name="heading">The heading's text.</param>
        public static void Section(string heading)
        {
            GUIStyle dividerLeftStyle = GUI.skin.FindStyle(DividerLeftStyleName);
            GUIStyle dividerRightStyle = GUI.skin.FindStyle(DividerRightStyleName);
            GUILayout.BeginHorizontal();

            if (dividerLeftStyle is not null)
                GUILayout.Box(GUIContent.none, dividerLeftStyle);

            GUILayout.Label(heading, GUI.skin.FindStyle(SectionStyleName) ?? GUI.skin.label);

            if (dividerRightStyle is not null)
                GUILayout.Box(GUIContent.none, dividerRightStyle);

            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// Draws a text field with its label beside it.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="text">The field's current text.</param>
        /// <returns>The field's text after this pass.</returns>
        public static string Field(string label, string text)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUI.skin.FindStyle(RowStyleName) ?? GUI.skin.label, GUILayout.Width(FieldLabelWidth), GUILayout.Height(ControlRowHeight));
            string editedText = GUILayout.TextField(text);
            GUILayout.EndHorizontal();

            return editedText;
        }

        /// <summary>
        /// Draws one row of a player list: an avatar, a name, and on the right either a badge or a button.
        /// </summary>
        /// <param name="avatar">The player's avatar, or <see langword="null"/> to leave its place empty while it loads.</param>
        /// <param name="name">The player's name.</param>
        /// <param name="badge">A short tag drawn on the right, such as HOST, or <see langword="null"/> for none.</param>
        /// <param name="buttonText">The text of a button drawn on the right, or <see langword="null"/> for none.</param>
        /// <returns><see langword="true"/> when the row's button was clicked this pass.</returns>
        public static bool PlayerRow(Texture avatar, string name, string badge = null, string buttonText = null)
        {
            float rowHeight = buttonText is null ? PlainRowHeight : ControlRowHeight;
            GUIStyle rowStyle = GUI.skin.FindStyle(RowStyleName) ?? GUI.skin.label;
            RectOffset nameMargin = rowStyle.margin;
            GUILayout.BeginHorizontal();

            // The avatar sits in a column as tall as the name with its margins, centred by the space either side of it, so the two
            // share a centre line.
            GUILayout.BeginVertical(GUILayout.Width(AvatarSize), GUILayout.Height(rowHeight + nameMargin.top + nameMargin.bottom));
            GUILayout.Space(nameMargin.top);
            GUILayout.FlexibleSpace();

            if (avatar != null)
                GUILayout.Box(avatar, GUIStyle.none, GUILayout.Width(AvatarSize), GUILayout.Height(AvatarSize));
            else
                GUILayout.Space(AvatarSize);

            GUILayout.FlexibleSpace();
            GUILayout.Space(nameMargin.bottom);
            GUILayout.EndVertical();

            GUILayout.Label(name, rowStyle, GUILayout.Height(rowHeight));
            GUILayout.FlexibleSpace();

            if (badge is not null)
                GUILayout.Label(badge, GUI.skin.FindStyle(BadgeStyleName) ?? GUI.skin.label, GUILayout.Height(rowHeight));

            bool isClicked = buttonText is not null && GUILayout.Button(buttonText, GUILayout.Width(RowButtonWidth));
            GUILayout.EndHorizontal();

            return isClicked;
        }

        /// <summary>
        /// Finds a named style in the current skin.
        /// </summary>
        /// <param name="name">The style's name.</param>
        /// <param name="fallback">The style to use when the skin has none by that name.</param>
        private static GUIStyle Style(string name, GUIStyle fallback) => GUI.skin.FindStyle(name) ?? fallback;
    }
}
