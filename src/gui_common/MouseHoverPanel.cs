using System;
using Godot;
using Godot.Collections;

/// <summary>
///   The panel that shows what the player is hovering over/inspecting.
/// </summary>
public partial class MouseHoverPanel : PanelContainer
{
#pragma warning disable CA2213 // Disposable fields should be disposed
    [Export]
    private Container categoriesContainer = null!;

    [Export]
    private Container nothingHereContainer = null!;
#pragma warning restore CA2213 // Disposable fields should be disposed

    private System.Collections.Generic.Dictionary<string, MouseHoverCategory> categories = new();

    /// <summary>
    ///   The array of category controls ordered based on their position in the scene tree.
    /// </summary>
    private Array<Node> categoryControls = new();

    private (Vector2 Direction, Vector4 Pane) viewOffset;

    [Export]
    public LabelSettings? HeadingSettings { get; set; }

    [Export]
    public LabelSettings? ReadingSettings { get; set; }

    public override void _Process(double delta)
    {
        if (Material is ShaderMaterial glass && IsVisibleInTree())
            HudGlassReflection.Update(this, glass, ref viewOffset);

        var visibleEntriesCount = 0;

        MouseHoverCategory? firstVisibleCategory = null;

        int categoryCount = categoryControls.Count;
        for (int i = 0; i < categoryCount; ++i)
        {
            var item = categoryControls[i];
            if (item is not MouseHoverCategory category)
            {
                if (item is Control { Visible: true })
                    ++visibleEntriesCount;

                continue;
            }

            var entriesCount = category.VisibleEntriesCount;
            category.Visible = entriesCount > 0;
            category.SeparatorVisible = firstVisibleCategory != null;
            visibleEntriesCount += entriesCount;

            if (firstVisibleCategory == null && category.Visible)
                firstVisibleCategory = category;
        }

        nothingHereContainer.Visible = visibleEntriesCount <= 0;
    }

    public void AddReport(Control report)
    {
        categoriesContainer.AddChild(report);
        categoryControls = categoriesContainer.GetChildren();
    }

    public void AddCategory(string internalName, LocalizedString displayName)
    {
        if (categories.ContainsKey(internalName))
            throw new InvalidOperationException("Category already exist for \"" + internalName + "\"");

        var categoryControl = new MouseHoverCategory(displayName, HeadingSettings);
        categories.Add(internalName, categoryControl);
        categoriesContainer.AddChild(categoryControl);

        categoryControls = categoriesContainer.GetChildren();
    }

    public void MoveCategory(string internalName, int position)
    {
        if (!categories.TryGetValue(internalName, out var categoryControl))
            throw new InvalidOperationException("Category doesn't exist for \"" + internalName + "\"");

        categoriesContainer.MoveChild(categoryControl, position);

        categoryControls = categoriesContainer.GetChildren();
    }

    /// <summary>
    ///   Adds a new inspected entity entry to the the given category. Throws
    ///   <see cref="System.InvalidOperationException"/> if the category doesn't exist.
    /// </summary>
    /// <param name="category">The category the inspectable falls under.</param>
    /// <param name="text">The inspectable's display name.</param>
    /// <param name="icon">The icon representing the inspectable.</param>
    /// <returns>The control created for the inspectable.</returns>
    /// <exception cref="System.InvalidOperationException">If the given category doesn't exist.</exception>
    public InspectedEntityLabel AddItem(string category, string text, Texture2D? icon = null)
    {
        if (!categories.TryGetValue(category, out var categoryControl))
            throw new InvalidOperationException("Can't add item, category doesn't exist for \"" + category + "\"");

        var label = new InspectedEntityLabel(text, icon, ReadingSettings);
        categoryControl.EmplaceLabel(label);

        return label;
    }

    /// <summary>
    ///   Clears all entries of the given category.
    /// </summary>
    /// <param name="category">If null, all categories.</param>
    public void ClearEntries(string? category = null)
    {
        if (category == null)
        {
            foreach (var categoryControl in categories)
            {
                categoryControl.Value.ClearEntries();
            }
        }
        else if (categories.TryGetValue(category, out var categoryControl))
        {
            categoryControl.ClearEntries();
        }
    }

    // Instances are created only through code
    // ReSharper disable once Godot.MissingParameterlessConstructor
    /// <summary>
    ///   Category of items in the hover panel, each category has a title and one or more items in it
    /// </summary>
    public partial class MouseHoverCategory : VBoxContainer
    {
#pragma warning disable CA2213 // Disposable fields should be disposed
        private Label titleLabel;
        private VBoxContainer container;
        private HSeparator separator;
#pragma warning restore CA2213 // Disposable fields should be disposed

        private LocalizedString title;

        public MouseHoverCategory(LocalizedString title, LabelSettings? headingSettings = null)
        {
            this.title = title;

            titleLabel = new Label
            {
                Text = title.ToString(),
                LabelSettings = headingSettings,
                CustomMinimumSize = new Vector2(0, 20),
            };

            container = new VBoxContainer();
            separator = new HSeparator { CustomMinimumSize = new Vector2(0, 5) };
        }

        public int TotalEntriesCount => container.GetChildCount();

        public int VisibleEntriesCount
        {
            get
            {
                int visibleCount = 0;

                int count = container.GetChildCount();
                for (int i = 0; i < count; ++i)
                {
                    if (container.GetChild<Control>(i).Visible)
                        ++visibleCount;
                }

                return visibleCount;
            }
        }

        public bool SeparatorVisible
        {
            get => separator.Visible;
            set => separator.Visible = value;
        }

        public override void _Ready()
        {
            AddChild(separator);

            var titleMargin = new MarginContainer();
            titleMargin.AddThemeConstantOverride("offset_left", 10);

            titleMargin.AddChild(titleLabel);
            AddChild(titleMargin);

            AddChild(container);
        }

        public override void _EnterTree()
        {
            base._EnterTree();
            Localization.Instance.OnTranslationsChanged += OnTranslationsChanged;
        }

        public override void _ExitTree()
        {
            base._ExitTree();
            Localization.Instance.OnTranslationsChanged -= OnTranslationsChanged;
        }

        public void EmplaceLabel(InspectedEntityLabel label)
        {
            container.AddChild(label);
        }

        public void ClearEntries()
        {
            container.FreeChildren();
        }

        private void OnTranslationsChanged()
        {
            titleLabel.Text = title.ToString();
        }
    }
}
