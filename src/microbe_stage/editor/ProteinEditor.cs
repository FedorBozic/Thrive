using System;
using System.Globalization;
using Godot;
using Systems;

/// <summary>
///   Details for a single metabolic system. All changes go through the existing upgrade history.
/// </summary>
public partial class ProteinEditor : ScrollContainer
{
#pragma warning disable CA2213 // Owned by the node tree.
    private readonly VBoxContainer list = new() { Name = "List", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Label title = new();
    private readonly Label summary = new();
    private readonly Label patch = new();
    private readonly Label target = new();
    private readonly Button factors = new() { Name = "InspectSystem" };
#pragma warning restore CA2213

    private Adjustment quality = null!;
    private Adjustment bias = null!;
    private Adjustment local = null!;
    private Action<OrganelleTemplate, ProteinAdaptation> apply = null!;

    public OrganelleTemplate? System { get; set; }

    public static string Output(OrganelleTemplate system, float level, IBiomeConditions biome)
    {
        float output = SimulationParameters.Instance.ProcessModifiers.Capacity(level,
            system.Upgrades?.Development ?? 0);
        var profile = system.Upgrades?.Protein ?? default;
        if (profile == default)
            return output.ToString("F2", CultureInfo.CurrentCulture);

        float min = float.MaxValue;
        float max = 0;
        foreach (var process in ProcessSystem.GetOrganelleProcesses(system))
        {
            float value = output * profile.Factor(process.Process, biome);
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        return max - min > 0.005f ? $"{min:F2}\u2013{max:F2}" : max.ToString("F2", CultureInfo.CurrentCulture);
    }

    public void Initialize(Action<OrganelleTemplate, ProteinAdaptation> change, Action back,
        Action<OrganelleTemplate> inspect)
    {
        Name = "ProteinEditor";
        apply = change;
        Visible = false;
        HorizontalScrollMode = ScrollMode.Disabled;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(list);
        list.AddThemeConstantOverride("separation", 5);
        var header = new HBoxContainer();
        list.AddChild(header);
        var close = new Button { Name = "Back", Text = "BACK" };
        close.AddThemeFontSizeOverride("font_size", 14);
        close.Pressed += back;
        header.AddChild(close);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.AddThemeFontSizeOverride("font_size", 17);
        header.AddChild(title);
        AddText(summary, 15, Colors.Aquamarine);
        AddText(patch, 14, Colors.White);
        factors.AddThemeFontSizeOverride("font_size", 14);
        factors.Connect(BaseButton.SignalName.Pressed, Callable.From(() => inspect(System!)));
        list.AddChild(factors);
        quality = AddAdjustment("Quality", (p, step) => p with { Quality = p.Quality + step });
        AddText(new Label { Text = Localization.Translate("BACTERIAL_CATALYSIS_HELP") }, 13, Colors.LightGray);
        bias = AddAdjustment("Bias", (p, step) => p with { Bias = p.Bias + step });
        AddText(new Label { Text = Localization.Translate("BACTERIAL_BIAS_HELP") }, 13, Colors.LightGray);
        local = AddAdjustment("Local", (p, step) => p with { Local = p.Local + step });
        AddText(target, 13, Colors.Aquamarine);
        AddText(new Label { Text = Localization.Translate("BACTERIAL_LOCAL_HELP") }, 13, Colors.LightGray);
        AddText(new Label { Text = Localization.Translate("BACTERIAL_PROTEIN_LIMIT") }, 13, Colors.LightGray);
    }

    public void Refresh(MicrobeSpecies parent, IBiomeConditions biome, bool freebuild)
    {
        var system = System!;
        factors.Text = Localization.Translate("PROCESS_INSPECT");
        factors.Visible = ProcessSystem.GetOrganelleProcesses(system).Count > 0;
        var inherited = BacterialExpression.InheritedSystem(parent, system)?.Upgrades?.Protein ?? default;
        var current = system.Upgrades?.Protein ?? default;
        float level = system.Upgrades?.Expression ?? 1;
        title.Text = system.Definition.Name;
        summary.Text = Localization.Translate("BACTERIAL_INVESTMENT").FormatSafe($"{level:F2}") + "   " +
            Localization.Translate("BACTERIAL_OUTPUT").FormatSafe(Output(system, level, biome));
        patch.Text = Localization.Translate("BACTERIAL_PATCH").FormatSafe(
            $"{ProteinAdaptation.PatchTemperature(biome):F0}", $"{biome.Ph:F1}");
        quality.Value.Text = Localization.Translate("BACTERIAL_CATALYSIS").FormatSafe(
            current.Quality, $"{current.Catalysis:F2}");
        bias.Value.Text = current.Bias switch
        {
            < 0 => Localization.Translate("BACTERIAL_AFFINITY").FormatSafe(-current.Bias),
            > 0 => Localization.Translate("BACTERIAL_TURNOVER").FormatSafe(current.Bias),
            _ => Localization.Translate("BACTERIAL_BALANCED"),
        };
        local.Value.Text = Localization.Translate("BACTERIAL_LOCAL").FormatSafe(current.Local);
        target.Visible = current.Local > 0;
        target.Text = Localization.Translate("BACTERIAL_OPTIMUM").FormatSafe(
            $"{current.Temperature:F0}", $"{current.Ph:F1}");
        foreach (var row in new[] { quality, bias, local })
        {
            row.Minus.Disabled = inherited.Limit(row.Change(current, -1), biome, freebuild) == current;
            row.Plus.Disabled = inherited.Limit(row.Change(current, 1), biome, freebuild) == current;
        }
    }

    private void AddText(Label label, int size, Color colour)
    {
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontSizeOverride("font_size", size);
        label.Modulate = colour;
        list.AddChild(label);
    }

    private Adjustment AddAdjustment(string name, Func<ProteinAdaptation, int, ProteinAdaptation> change)
    {
        list.AddChild(new HSeparator());
        var line = new HBoxContainer { Name = name };
        list.AddChild(line);
        var minus = new Button { Name = "Minus", Text = "-", CustomMinimumSize = new Vector2(36, 32) };
        var plus = new Button { Name = "Plus", Text = "+", CustomMinimumSize = new Vector2(36, 32) };
        var value = new Label
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        value.AddThemeFontSizeOverride("font_size", 15);
        line.AddChild(minus);
        line.AddChild(value);
        line.AddChild(plus);
        minus.Pressed += () => apply(System!, change(System!.Upgrades?.Protein ?? default, -1));
        plus.Pressed += () => apply(System!, change(System!.Upgrades?.Protein ?? default, 1));
        return new Adjustment(minus, plus, value, change);
    }

    private sealed record Adjustment(Button Minus, Button Plus, Label Value,
        Func<ProteinAdaptation, int, ProteinAdaptation> Change);
}
