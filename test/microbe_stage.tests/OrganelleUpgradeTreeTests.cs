using System;
using System.Linq;
using System.Reflection;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class OrganelleUpgradeTreeTests
{
    [TestCase]
    public void CardsAndTreesDiscoverAllUpgrades()
    {
        using var session = new Session();
        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles())
        {
            bool available = definition.AvailableUpgrades.Count > 0 || !string.IsNullOrEmpty(definition.UpgradeGUI);
            if (!available && definition.InternalName != "cytoplasm")
                continue;

            var copy = new OrganelleTemplate(definition, default, 0);
            var card = new OrganelleCard();
            try
            {
                card.Initialize(definition, () => { }, icon => session.Open(copy, icon), null, (_, _, _) => { });
                ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
                card.ShowCopy(copy);
                AssertThat(card.FindChild("Upgrade", owned: false) == null).IsTrue();
                var button = card.FindChild("UpgradeIcon", owned: false) as UpgradeIconButton;
                AssertThat(button != null).IsEqual(available);
                if (!available)
                    continue;

                AssertThat(button!.FocusMode).IsEqual(Control.FocusModeEnum.All);
                button.EmitSignal(BaseButton.SignalName.Pressed);
                AssertThat(session.Tree.Visible).IsTrue();
                var nodes = session.Tree.GetNode("Graph").GetChildren().Cast<UpgradeIconButton>().ToList();
                AssertThat(nodes.Count(node => node.Selected)).IsEqual(1);
                AssertThat(session.Tree.ConnectionCount).IsEqual(nodes.Count - 1);
                AssertThat(session.Apply.Disabled).IsTrue();
                foreach (var feature in definition.AvailableUpgrades.Keys)
                    AssertThat(nodes.Any(node => node.Name == feature)).IsTrue();

                foreach (var node in nodes.Skip(1))
                {
                    node.EmitSignal(BaseButton.SignalName.Pressed);
                    AssertThat(session.Component.Preview != null).IsTrue();
                    AssertThat(copy.Upgrades == null).IsTrue();
                }

                session.Close();
                AssertThat(session.Component.Preview == null).IsTrue();
                AssertThat(session.Component.Edits).IsEqual(0);
            }
            finally
            {
                card.Free();
            }
        }
    }

    [TestCase]
    public void BacterialFlagellumLengthPreviewsWithoutChangingTheInstalledCopy()
    {
        const string Path = "Inspector/Body/Scroll/Content/Settings/FlagellumUpgradeGUI";
        using var session = new Session();
        var definition = SimulationParameters.Instance.GetOrganelleType("flagellum");
        var copy = new OrganelleTemplate(definition, default, 0)
        {
            BacterialGeometry = new BacterialGeometry(default),
            VisualOrigin = 0x1234567A,
        };

        session.Open(copy);
        var controls = session.Tree.GetNode<FlagellumUpgradeGUI>(Path);
        var model = controls.GetNode<BacterialFlagellum>("Preview/Viewport/BacterialFlagellum");
        var material = (ShaderMaterial)model.Motors[0].MaterialOverride;
        var patterns = controls.GetNode<OptionButton>("Arrangement");
        patterns.Select((int)FlagellarArrangement.Lateral);
        patterns.EmitSignal(OptionButton.SignalName.ItemSelected, patterns.Selected);
        AssertThat(model.Motors.Count).IsEqual(4);
        var coil = material.GetShaderParameter("coil").AsVector4();
        AssertThat(coil.X).IsGreater(coil.Y);
        controls.GetNode<Slider>("HSlider").Value = -1;
        AssertThat(material.GetShaderParameter("filamentLength").AsSingle()).IsEqual(2.4f);
        AssertThat(material.GetShaderParameter("coil").AsVector4()).IsEqual(coil);
        session.Close();
        AssertThat(copy.Upgrades == null).IsTrue();

        session.Open(copy);
        patterns = session.Tree.GetNode<OptionButton>(Path + "/Arrangement");
        patterns.Select((int)FlagellarArrangement.Amphitrichous);
        patterns.EmitSignal(OptionButton.SignalName.ItemSelected, patterns.Selected);
        session.Tree.GetNode<Slider>(Path + "/HSlider").Value = 1.5;
        AssertThat(copy.Upgrades == null).IsTrue();
        session.Confirm();
        var installed = (FlagellumUpgrades)copy.Upgrades!.CustomUpgradeData!;
        AssertThat(installed.LengthFraction).IsEqual(1.5f);
        AssertThat(installed.Arrangement).IsEqual(FlagellarArrangement.Amphitrichous);
        AssertThat(session.Component.Edits).IsEqual(1);

        // Nucleated cells retain the animated skeleton and its original scale upgrade.
        session.Open("flagellum");
        AssertThat(session.Tree.GetNode<Control>(Path + "/Preview").Visible).IsFalse();
        AssertThat(definition.TryGetGraphicsScene(copy.Upgrades, out var standard)).IsTrue();
        AssertThat(standard.LoadedScene.ResourcePath).IsEqual("res://assets/models/organelles/Flagellum.tscn");
        AssertThat(definition.GetUpgradesSizeModification(copy.Upgrades).Z).IsGreater(Constants.DEFAULT_HEX_SIZE);
    }

    [TestCase]
    public void PigmentChangesKeepExpressionAndRespectTheBudget()
    {
        using var session = new Session();
        var definition = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        var copy = new OrganelleTemplate(definition, default, 0) { ModifiableUpgrades = new OrganelleUpgrades() };
        var expression = definition.ExpressionSlider!;
        copy.ModifiableUpgrades.SetSlider(expression, 6);
        session.Owner.Affordable = false;
        session.Open(copy);
        AssertThat(session.Choice("pigmentRed").Disabled).IsTrue();
        session.Select("pigmentRed");
        AssertThat(session.Component.Preview == null).IsTrue();
        session.Close();

        session.Owner.Affordable = true;
        session.Open(copy);
        session.Select("pigmentRed");
        session.Select("pigmentPurple");
        AssertThat(copy.Upgrades!.UnlockedFeatures.Count).IsEqual(0);
        AssertThat(session.Component.Preview!.NewUpgrades.UnlockedFeatures.Single()).IsEqual("pigmentPurple");
        session.Confirm();
        AssertThat(session.Component.Edits).IsEqual(1);
        AssertThat(copy.Upgrades.UnlockedFeatures.Single()).IsEqual("pigmentPurple");
        AssertThat(expression.Level(copy.Upgrades)).IsEqual(6);

        session.Open(copy);
        AssertThat(session.Choice("pigmentPurple").Selected).IsTrue();
        session.Select(Constants.ORGANELLE_UPGRADE_SPECIAL_NONE);
        session.Confirm();
        AssertThat(copy.Upgrades.UnlockedFeatures.Count).IsEqual(0);
        AssertThat(expression.Level(copy.Upgrades)).IsEqual(6);
    }

    [TestCase]
    public void ToxinTypeAndStrengthAreOneEdit()
    {
        using var session = new Session();
        var copy = session.Open("oxytoxyProteins");
        session.Select("channel");
        session.Tree.GetNode<Slider>("Inspector/Body/Scroll/Content/Settings/ToxinUpgradeGUI/HSlider").Value = 0.4;
        AssertThat(copy.Upgrades == null).IsTrue();
        session.Confirm();
        AssertThat(session.Component.Edits).IsEqual(1);
        AssertThat(copy.Upgrades.GetToxinTypeFromUpgrades()).IsEqual(ToxinType.ChannelInhibitor);
        var toxin = (ToxinUpgrades)copy.Upgrades!.CustomUpgradeData!;
        AssertThat(toxin.BaseType).IsEqual(ToxinType.ChannelInhibitor);
        AssertThat(toxin.Toxicity).IsEqual(0.4f);
    }

    [TestCase]
    public void CustomChoicesUseEligibleEnzymesAndCompounds()
    {
        using var session = new Session();
        session.Open("lysosome");
        foreach (var enzyme in SimulationParameters.Instance.GetHydrolyticEnzymes())
        {
            AssertThat(session.Choice(enzyme.InternalName).Selected)
                .IsEqual(enzyme.InternalName == Constants.LIPASE_ENZYME);
        }

        session.Close();
        var copy = session.Open("vacuole");
        foreach (var blocked in VacuoleUpgradeGUI.BlockedSpecializedCompounds)
        {
            var name = SimulationParameters.Instance.GetCompoundDefinition(blocked).InternalName;
            AssertThat(session.Tree.HasNode("Graph/" + name)).IsFalse();
        }

        session.Select("glucose");
        session.Confirm();
        AssertThat(((StorageComponentUpgrades)copy.Upgrades!.CustomUpgradeData!).SpecializedFor)
            .IsEqual(Compound.Glucose);
    }

    public class EditorProxy : DispatchProxy
    {
        public bool Affordable { get; set; } = true;
        public OrganelleUpgradeActionData? Preview { get; private set; }
        public int Edits { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod!.Name)
            {
                case "get_FreeBuilding":
                    return false;
                case "WhatWouldActionsCost":
                    return 10.0;
                case "CheckEnoughMPForAction":
                    return Affordable || (double)args![0]! == 0;
                case "ShowOrganelleUpgradeCostPreview":
                    Preview = (OrganelleUpgradeActionData?)args![0];
                    return null;
                case "EndOrganelleUpgradeCostPreview":
                    Preview = null;
                    return null;
                case "ApplyOrganelleUpgrade":
                    var edit = (OrganelleUpgradeActionData)args![0]!;
                    edit.UpgradedOrganelle.ModifiableUpgrades = edit.NewUpgrades;
                    ++Edits;
                    return true;
                default:
                    throw new NotSupportedException(targetMethod.Name);
            }
        }
    }

    private sealed class Session : IDisposable
    {
        private readonly GameProperties game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings
        {
            Seed = 101,
        });

        private readonly ICellEditorData owner = DispatchProxy.Create<ICellEditorData, EditorProxy>();
        private readonly ICellEditorComponent component = DispatchProxy.Create<ICellEditorComponent, EditorProxy>();

#pragma warning disable CA2213 // The scene and its children are freed in Dispose.
        private readonly OrganelleUpgradeGUI gui = GD.Load<PackedScene>(
            "res://src/microbe_stage/editor/upgrades/OrganelleUpgradeGUI.tscn").Instantiate<OrganelleUpgradeGUI>();

        public Session()
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(gui);
            Tree = gui.GetNode<UpgradeTree>("UpgradeTree");
            Apply = Tree.GetNode<Button>("Inspector/Body/Buttons/Apply");
        }

        public UpgradeTree Tree { get; }
        public Button Apply { get; }
#pragma warning restore CA2213

        public EditorProxy Owner => (EditorProxy)owner;
        public EditorProxy Component => (EditorProxy)component;

        public OrganelleTemplate Open(string name)
        {
            var copy = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType(name), default, 0);
            Open(copy);
            return copy;
        }

        public void Open(OrganelleTemplate copy, Control? origin = null)
        {
            gui.OpenForOrganelle(copy, component, owner, 1, game, origin);
            ModalManager.Instance._Process(0);
            AssertThat(Tree.Visible).IsTrue();
        }

        public UpgradeIconButton Choice(string id) => Tree.GetNode<UpgradeIconButton>("Graph/" + id);

        public void Select(string id) => Choice(id).EmitSignal(BaseButton.SignalName.Pressed);

        public void Confirm()
        {
            AssertThat(Apply.Disabled).IsFalse();
            Apply.EmitSignal(BaseButton.SignalName.Pressed);
            ModalManager.Instance._Process(0);
            AssertThat(Tree.Visible).IsFalse();
        }

        public void Close()
        {
            Tree.Close();
            ModalManager.Instance._Process(0);
        }

        public void Dispose()
        {
            Close();
            gui.Free();
        }
    }
}
