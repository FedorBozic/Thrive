using System;
using System.Linq;
using System.Reflection;
using GdUnit4;
using Godot;
using Newtonsoft.Json;
using UnlockConstraints;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class OrganelleUpgradeTreeTests
{
    [TestCase]
    public void ChemoreceptorChoicesAreExclusiveAndInherited()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("chemoreceptor");
        var receptor = new OrganelleTemplate(definition, default, 0);
        var layout = new OrganelleLayout<OrganelleTemplate>();
        AssertThat(Chemoreception.Target(layout.Organelles)).IsEqual(Compound.Invalid);
        layout.Add(receptor);
        layout.SetBacterialShape(default(MorphologySettings));
        AssertThat(BacterialSystemLayout.FindSpace(layout, receptor.Clone())).IsFalse();
        AssertThat(BacterialExpression.Maintenance(receptor)).IsGreater(0.0f);
        AssertThat(Chemoreception.Target(layout.Organelles)).IsEqual(Compound.Phosphates);
        var upgrades = new OrganelleUpgrades();
        receptor.ModifiableUpgrades = upgrades;
        var choices = OrganelleUpgradeChoice.Features(receptor).ToArray();
        AssertThat(choices.Length).IsEqual(6);
        foreach (var option in choices.Where(o => !o.Installed))
        {
            option.Configure(upgrades);
            var target = Chemoreception.Target(layout.Organelles);
            AssertThat(SimulationParameters.GetCompound(target).InternalName).IsEqual(option.Id);
            AssertThat(upgrades.UnlockedFeatures.Count).IsEqual(1);
            AssertThat(Chemoreception.Target([receptor.Clone()])).IsEqual(target);
        }

        choices.Single(o => o.Installed).Configure(upgrades);
        AssertThat(Chemoreception.Target(layout.Organelles)).IsEqual(Compound.Phosphates);
    }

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
            if (definition.HasPilusComponent)
                copy.BacterialGeometry = new BacterialGeometry(default);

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
    public void InjectorLayoutPreviewsAllThreeSystemsAndPreservesSliderLevels()
    {
        const string Path = "Inspector/Body/Scroll/Content/Settings/";
        using var session = new Session();
        var species = SimulationCacheTestFixtures.CreateMicrobe(1, "trio", "single", "cytoplasm",
            "contractileInjector", "pilus", "flagellum");
        species.Morphology = species.Morphology with { VolumeChange = 100, OrganicShare = 5 };
        session.Owner.Cell = species;
        session.Owner.Systems = species.Organelles;
        session.Owner.FreeBuild = true;
        var system = species.Organelles[1];
        system.ModifiableUpgrades = new OrganelleUpgrades();
        var penetration = system.Definition.PenetrationSlider!;
        var strength = system.Definition.PayloadStrengthSlider!;
        var speed = system.Definition.ReassemblySpeedSlider!;
        system.ModifiableUpgrades.SetSlider(penetration, 2);
        system.ModifiableUpgrades.SetSlider(strength, 3);
        system.ModifiableUpgrades.SetSlider(speed, 1);
        session.Open(system);
        var controls = session.Tree.GetNode<InjectorUpgradeGUI>(Path + "InjectorUpgradeGUI");
        AssertThat(controls.GetNode<Control>("Occupancy").Visible).IsTrue();
        var view = controls.GetNode<SubViewport>("Preview/Viewport");
        var model = view.GetNode<ContractileInjector>("ContractileInjector");
        var motor = view.GetNode<BacterialFlagellum>("BacterialFlagellum").Motors[0];
        var fibre = view.GetNode<BacterialPilus>("BacterialPilus").Attachments[0];
        var hook = motor.Transform;
        var root = fibre.Transform;
        AssertThat(session.Choice("Polar").Selected).IsTrue();
        var abundance = controls.GetNode<Slider>("Controls/Abundance");
        var spread = controls.GetNode<Slider>("Controls/Spread");
        var membrane = controls.GetNode<Label>("Occupancy/Membrane/Load");
        var protein = controls.GetNode<Label>("Occupancy/Protein/Load");

        // The readings exclude the DOM transporters and other systems on this edited body.
        var body = new BacterialGeometry(species.Morphology);
        var installed = species.Physiology;
        float singleMembrane = 0.05f / body.Area;
        float singleProtein = 0.15f / body.Volume;
        AssertThat(membrane.Text).IsEqual($"{singleMembrane:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{singleProtein:0.0##%}");
        AssertThat(spread.Visible).IsFalse();
        session.Select("Lateral");
        AssertThat(membrane.Text).IsEqual($"{singleMembrane:0.0#%} → {0.08f / body.Area:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{singleProtein:0.0##%} → {0.33f / body.Volume:0.0##%}");
        AssertThat(abundance.Step).IsEqual(2.0);
        abundance.Value = 6;
        string sixMembrane = $"{singleMembrane:0.0#%} → {0.10f / body.Area:0.0#%}";
        string sixProtein = $"{singleProtein:0.0##%} → {0.45f / body.Volume:0.0##%}";
        AssertThat(membrane.Text).IsEqual(sixMembrane);
        AssertThat(protein.Text).IsEqual(sixProtein);
        spread.Value = 70;
        controls.GetNode<Slider>("Controls/Inclination").Value = -15;
        AssertThat(membrane.Text).IsEqual(sixMembrane);
        AssertThat(protein.Text).IsEqual(sixProtein);
        AssertThat(model.Attachments.Count).IsEqual(6);
        AssertThat(motor.Transform).IsEqual(hook);
        AssertThat(fibre.Transform).IsEqual(root);
        session.Select("RearPolar");
        AssertThat(membrane.Text).IsEqual($"{singleMembrane:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{singleProtein:0.0##%}");
        AssertThat(model.Attachments.Count).IsEqual(1);
        session.Select("Lateral");
        AssertThat(abundance.Value).IsEqual(6.0);
        AssertThat(spread.Value).IsEqual(70.0);
        AssertThat(membrane.Text).IsEqual(sixMembrane);
        AssertThat(protein.Text).IsEqual(sixProtein);
        AssertThat(system.Upgrades!.CustomUpgradeData == null).IsTrue();
        AssertThat(species.Physiology == installed).IsTrue();
        session.Confirm();
        AssertThat(session.Component.Edits).IsEqual(1);
        var applied = species.Physiology;
        AssertThat(applied.MembraneLoad - installed.MembraneLoad).IsEqualApprox(0.05f / body.Area, 0.000001f);
        AssertThat(applied.ProteinLoad - installed.ProteinLoad).IsEqualApprox(0.30f / body.Volume, 0.000001f);
        AssertThat(penetration.Level(system.Upgrades)).IsEqual(2);
        AssertThat(strength.Level(system.Upgrades)).IsEqual(3);
        AssertThat(speed.Level(system.Upgrades)).IsEqual(1);
        var expected = new InjectorUpgrades(InjectorArrangement.Lateral, 6, 70, -15);
        AssertThat(InjectorUpgrades.From(system.Upgrades) == expected).IsTrue();

        session.Open(species.Organelles[2]);
        view = session.Tree.GetNode<SubViewport>(Path + "PilusUpgradeGUI/Preview/Viewport");
        AssertThat(view.GetNode<ContractileInjector>("ContractileInjector").Attachments.Count).IsEqual(6);
        session.Select("Peritrichous");
        session.Close();
        session.Open(species.Organelles[3]);
        view = session.Tree.GetNode<SubViewport>(Path + "FlagellumUpgradeGUI/Preview/Viewport");
        AssertThat(view.GetNode<ContractileInjector>("ContractileInjector").Attachments.Count).IsEqual(6);
        session.Close();
        session.Open(system);
        AssertThat(session.Choice("Lateral").Selected).IsTrue();
        var readings = session.Tree.GetNode<AppendageOccupancy>(Path + "InjectorUpgradeGUI/Occupancy");
        AssertThat(readings.GetNode<Label>("Membrane/Load").Text).IsEqual($"{0.10f / body.Area:0.0#%}");
        AssertThat(readings.GetNode<Label>("Protein/Load").Text).IsEqual($"{0.45f / body.Volume:0.0##%}");
        AssertThat(session.Apply.Disabled).IsTrue();
    }

    [TestCase]
    public void PilusDistributionKeepsDraftsAndCommitsOneSystem()
    {
        const string Path = "Inspector/Body/Scroll/Content/Settings/PilusUpgradeGUI";
        using var session = new Session();
        var definition = SimulationParameters.Instance.GetOrganelleType("pilus");
        var system = new OrganelleTemplate(definition, default, 0)
        {
            BacterialGeometry = new BacterialGeometry(default(MorphologySettings).ChangeForm(BacterialForm.Rod)),
            VisualOrigin = 0x1234567B,
        };

        session.Open(system);
        var controls = session.Tree.GetNode<PilusUpgradeGUI>(Path);
        var model = controls.GetNode<BacterialPilus>("Preview/Viewport/BacterialPilus");
        AssertThat(definition.AvailableUpgrades.Count).IsEqual(0);
        AssertThat(OrganelleUpgradeGUI.IsAvailable(definition, false)).IsFalse();
        AssertThat(session.Tree.GetNode("Graph").GetChildCount()).IsEqual(Enum.GetValues<PilusArrangement>().Length);
        AssertThat(session.Choice("Polar").Selected).IsTrue();
        AssertThat(session.Apply.Disabled).IsTrue();
        AssertThat(model.Attachments.Count).IsEqual(1);
        var abundance = controls.GetNode<Slider>("Controls/Abundance");
        var spread = controls.GetNode<Slider>("Controls/Spread");
        AssertThat(spread.Visible).IsFalse();
        abundance.Value = 5;
        AssertThat(model.Attachments.Count).IsEqual(5);
        AssertThat(spread.Visible).IsTrue();
        session.Select("Bipolar");
        AssertThat(abundance.Step).IsEqual(2.0);
        abundance.Value = 8;
        session.Select("Polar");
        AssertThat(abundance.Value).IsEqual(5.0);
        session.Select("Peritrichous");
        AssertThat(abundance.Step).IsEqual(1.0);
        abundance.Value = 11;
        var previous = model.Attachments[0].Position;
        spread.Value = 95;
        AssertThat(model.Attachments[0].Position).IsNotEqual(previous);
        AssertThat(system.Upgrades == null).IsTrue();
        session.Close();
        AssertThat(system.Upgrades == null).IsTrue();
        AssertThat(session.Component.Edits).IsEqual(0);

        session.Open(system);
        session.Select("Peritrichous");
        controls = session.Tree.GetNode<PilusUpgradeGUI>(Path);
        controls.GetNode<Slider>("Controls/Abundance").Value = 9;
        controls.GetNode<Slider>("Controls/Spread").Value = 80;
        controls.GetNode<Slider>("Controls/Inclination").Value = -15;
        session.Confirm();
        var installed = new PilusUpgrades(PilusArrangement.Peritrichous, 9, 80, -15);
        AssertThat(PilusUpgrades.From(system.Upgrades) == installed).IsTrue();
        AssertThat(session.Component.Edits).IsEqual(1);
        AssertThat(system.VisualOrigin).IsEqual(0x1234567BU);
        session.Open(system);
        AssertThat(session.Choice("Peritrichous").Selected).IsTrue();
        AssertThat(session.Tree.GetNode<Slider>(Path + "/Controls/Abundance").Value).IsEqual(9.0);
        AssertThat(session.Apply.Disabled).IsTrue();
        session.Close();
    }

    [TestCase]
    public void PilusPreviewComparesTheTotalOnBothPolesAndRetainsTheStrengthDials()
    {
        const string Path = "Inspector/Body/Scroll/Content/Settings/PilusUpgradeGUI";
        using var session = new Session();
        var shape = new MorphologySettings { VolumeChange = 700 }.ChangeForm(BacterialForm.Rod);
        var geometry = new BacterialGeometry(shape);
        var definition = SimulationParameters.Instance.GetOrganelleType("pilus");
        var upgrades = new OrganelleUpgrades { CustomUpgradeData = new PilusUpgrades(PilusArrangement.Peritrichous) };
        upgrades.SetSlider(definition.Sliders[PilusStrength.AdhesionId], 1);
        upgrades.SetSlider(definition.Sliders[PilusStrength.LocomotionId], 2);
        var system = new OrganelleTemplate(definition, default, 0)
        {
            BacterialGeometry = geometry,
            ModifiableUpgrades = upgrades,
        };

        session.Open(system);
        var controls = session.Tree.GetNode<PilusUpgradeGUI>(Path);
        var membrane = controls.GetNode<Label>("Occupancy/Membrane/Load");
        var protein = controls.GetNode<Label>("Occupancy/Protein/Load");
        var abundance = controls.GetNode<Slider>("Controls/Abundance");
        var installed = BacterialPhysiology.Calculate([system], shape);
        AssertThat(controls.GetNode<Control>("Occupancy").Visible).IsTrue();
        AssertThat(membrane.Text).IsEqual($"{installed.MembraneLoad:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{installed.ProteinLoad:0.0##%}");
        abundance.Value = 7;
        AssertThat(membrane.Text).IsEqual($"{installed.MembraneLoad:0.0#%} → {0.147f / geometry.Area:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{installed.ProteinLoad:0.0##%} → {0.119f / geometry.Volume:0.0##%}");
        session.Select("Bipolar");
        abundance.Value = 6;
        AssertThat(membrane.Text).IsEqual($"{installed.MembraneLoad:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{installed.ProteinLoad:0.0##%}");
        abundance.Value = 12;
        var draftMembrane = membrane.Text;
        var draftProtein = protein.Text;
        controls.GetNode<Slider>("Controls/Spread").Value = 80;
        controls.GetNode<Slider>("Controls/Inclination").Value = 20;
        AssertThat(membrane.Text).IsEqual(draftMembrane);
        AssertThat(protein.Text).IsEqual(draftProtein);
        AssertThat(BacterialPhysiology.Calculate([system], shape) == installed).IsTrue();
        session.Confirm();

        var applied = BacterialPhysiology.Calculate([system], shape);
        AssertThat(draftMembrane).IsEqual($"{installed.MembraneLoad:0.0#%} → {applied.MembraneLoad:0.0#%}");
        AssertThat(draftProtein).IsEqual($"{installed.ProteinLoad:0.0##%} → {applied.ProteinLoad:0.0##%}");
        AssertThat(PilusStrength.From(definition, system.Upgrades) == new PilusStrength(1, 2)).IsTrue();
        AssertThat(PilusUpgrades.From(system.Upgrades).Abundance).IsEqual(12);
    }

    [TestCase]
    public void BothAppendagePreviewsUseTheEditedCellAndLeaveTheOtherSystemIntact()
    {
        const string Path = "Inspector/Body/Scroll/Content/Settings/";
        using var session = new Session();
        var species = SimulationCacheTestFixtures.CreateMicrobe(1, "pair", "single", "cytoplasm", "pilus",
            "flagellum");
        species.VisualTraits = new ConservedVisualTraits(1, FlagellumHueOffset: 45, PilusHueOffset: 315);
        session.Owner.Cell = species;
        var systems = species.Organelles;
        session.Owner.Systems = systems;
        session.Owner.FreeBuild = true;
        systems[1].ModifiableUpgrades = new OrganelleUpgrades
        {
            CustomUpgradeData = new PilusUpgrades(PilusArrangement.RearPolar, 1),
        };

        session.Open(systems[1]);
        var viewport = session.Tree.GetNode<SubViewport>(Path + "PilusUpgradeGUI/Preview/Viewport");
        var pili = viewport.GetNode<BacterialPilus>("BacterialPilus");
        var flagellum = viewport.GetNode<BacterialFlagellum>("BacterialFlagellum");
        var shared = pili.Attachments[0].Position;
        CheckColours();
        AssertThat(shared.DistanceTo(flagellum.Motors[0].Position)).IsGreater(0.3f);
        session.Close();

        session.Open(systems[2]);
        viewport = session.Tree.GetNode<SubViewport>(Path + "FlagellumUpgradeGUI/Preview/Viewport");
        pili = viewport.GetNode<BacterialPilus>("BacterialPilus");
        flagellum = viewport.GetNode<BacterialFlagellum>("BacterialFlagellum");
        AssertThat(pili.Attachments[0].Position.IsEqualApprox(shared)).IsTrue();
        session.Select("Lophotrichous");
        CheckColours();
        AssertThat(flagellum.Motors.Count).IsEqual(3);
        foreach (var motor in flagellum.Motors)
            AssertThat(pili.Attachments[0].Position.DistanceTo(motor.Position)).IsGreater(0.3f);

        session.Close();
        AssertThat(session.Component.Edits).IsEqual(0);

        void CheckColours()
        {
            var fibre = (ShaderMaterial)pili.Attachments[0].MaterialOverride;
            var motor = (ShaderMaterial)flagellum.Motors[0].MaterialOverride;
            AssertThat(fibre.GetShaderParameter("tint").AsColor()).IsEqual(species.VisualTraits.PilusColour);
            AssertThat(motor.GetShaderParameter("tint").AsColor()).IsEqual(species.VisualTraits.FlagellumColour);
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
            BacterialGeometry = new BacterialGeometry(default(MorphologySettings).ChangeForm(BacterialForm.Rod)),
            VisualOrigin = 0x1234567A,
        };

        session.Open(copy);
        var controls = session.Tree.GetNode<FlagellumUpgradeGUI>(Path);
        var model = controls.GetNode<BacterialFlagellum>("Preview/Viewport/BacterialFlagellum");
        var material = (ShaderMaterial)model.Motors[0].MaterialOverride;
        AssertThat(session.Tree.GetNode("Graph").GetChildCount()).IsEqual(7);
        AssertThat(session.Tree.ConnectionCount).IsEqual(8);
        AssertThat(session.Choice("Peritrichous").Disabled).IsTrue();
        session.Select("Peritrichous");
        AssertThat(session.Component.Preview == null).IsTrue();
        session.Select("Lateral");
        AssertThat(model.Motors.Count).IsEqual(4);
        controls.GetNode<Slider>("Controls/Abundance").Value = 8;
        AssertThat(model.Motors.Count).IsEqual(8);
        var original = model.Motors[0].Transform;
        controls.GetNode<Slider>("Controls/Spread").Value = 85;
        AssertThat(model.Motors[0].Position).IsNotEqual(original.Origin);
        controls.GetNode<Slider>("Controls/Inclination").Value = 25;
        AssertThat(model.Motors[0].Basis.Z.Y).IsLess(0.0f);
        var coil = material.GetShaderParameter("coil").AsVector4();
        AssertThat(coil.X).IsGreater(coil.Y);
        controls.GetNode<Slider>("Controls/HSlider").Value = -1;
        AssertThat(material.GetShaderParameter("filamentLength").AsSingle()).IsEqual(2.4f);
        AssertThat(material.GetShaderParameter("coil").AsVector4()).IsEqual(coil);
        session.Close();
        AssertThat(copy.Upgrades == null).IsTrue();

        session.Open(copy);
        session.Select("Lophotrichous");
        session.Tree.GetNode<Slider>(Path + "/Controls/Abundance").Value = 5;
        session.Tree.GetNode<Slider>(Path + "/Controls/Spread").Value = 70;
        session.Tree.GetNode<Slider>(Path + "/Controls/Inclination").Value = -35;
        session.Select("Amphitrichous");
        AssertThat(session.Tree.GetNode<Slider>(Path + "/Controls/Abundance").Visible).IsFalse();
        session.Select("Lophotrichous");
        session.Tree.GetNode<Slider>(Path + "/Controls/HSlider").Value = 1.5;
        AssertThat(copy.Upgrades == null).IsTrue();
        session.Confirm();
        var installed = (FlagellumUpgrades)copy.Upgrades!.CustomUpgradeData!;
        AssertThat(installed.LengthFraction).IsEqual(1.5f);
        AssertThat(installed.Distribution == new FlagellarDistribution(
            FlagellarArrangement.Lophotrichous, 5, 70, -35)).IsTrue();
        AssertThat(session.Component.Edits).IsEqual(1);

        session.Open(copy);
        AssertThat(session.Choice("Lophotrichous").Selected).IsTrue();
        AssertThat(session.Choice("Amphilophotrichous").Disabled).IsTrue();
        AssertThat(session.Tree.GetNode<Slider>(Path + "/Controls/Abundance").Value).IsEqual(5.0);
        AssertThat(session.Apply.Disabled).IsTrue();
        session.Close();

        // Nucleated cells retain the animated skeleton and its original scale upgrade.
        session.Open("flagellum");
        AssertThat(session.Tree.GetNode<Control>(Path + "/Preview").Visible).IsFalse();
        AssertThat(session.Tree.GetNode<Control>(Path + "/Occupancy").Visible).IsFalse();
        AssertThat(definition.TryGetGraphicsScene(copy.Upgrades, out var standard)).IsTrue();
        AssertThat(standard.LoadedScene.ResourcePath).IsEqual("res://assets/models/organelles/Flagellum.tscn");
        AssertThat(definition.GetUpgradesSizeModification(copy.Upgrades).Z).IsGreater(Constants.DEFAULT_HEX_SIZE);
    }

    [TestCase]
    public void FlagellarPreviewComparesInstalledAndDraftSharesOnTheEditedBody()
    {
        const string Path = "Inspector/Body/Scroll/Content/Settings/FlagellumUpgradeGUI";
        using var session = new Session();
        var shape = new MorphologySettings { VolumeChange = 700 };
        var definition = SimulationParameters.Instance.GetOrganelleType("flagellum");
        var copy = new OrganelleTemplate(definition, default, 0) { BacterialGeometry = new BacterialGeometry(shape) };
        session.Open(copy);
        var controls = session.Tree.GetNode<FlagellumUpgradeGUI>(Path);
        var membrane = controls.GetNode<Label>("Occupancy/Membrane/Load");
        var protein = controls.GetNode<Label>("Occupancy/Protein/Load");
        var length = controls.GetNode<Slider>("Controls/HSlider");
        var installed = BacterialPhysiology.Calculate([copy], shape);
        AssertThat(controls.GetNode<Control>("Occupancy").Visible).IsTrue();
        AssertThat(membrane.Text).IsEqual($"{installed.MembraneLoad:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{installed.ProteinLoad:0.0##%}");

        // A single slider step changes protein by 0.00625 percentage points at this volume.
        length.Value = 0.05;
        AssertThat(membrane.Text).IsEqual($"{installed.MembraneLoad:0.0#%}");
        AssertThat(protein.Text).IsEqual($"{installed.ProteinLoad:0.0##%} → {0.0505f / 8:0.0##%}");
        length.Value = 0.10;
        AssertThat(protein.Text).IsEqual($"{installed.ProteinLoad:0.0##%} → {0.051f / 8:0.0##%}");
        length.Value = 0;
        session.Select("Lophotrichous");
        AssertThat(membrane.Text).IsEqual($"{installed.MembraneLoad:0.0#%} → {0.12f / 4:0.0#%}");
        controls.GetNode<Slider>("Controls/Abundance").Value = 6;
        AssertThat(protein.Text).IsEqual($"{installed.ProteinLoad:0.0##%} → {0.20f / 8:0.0##%}");
        length.Value = 3;
        var draftMembrane = membrane.Text;
        var draftProtein = protein.Text;
        AssertThat(copy.Upgrades == null).IsTrue();
        session.Confirm();

        var applied = BacterialPhysiology.Calculate([copy], shape);
        AssertThat(draftMembrane).IsEqual($"{installed.MembraneLoad:0.0#%} → {applied.MembraneLoad:0.0#%}");
        AssertThat(draftProtein).IsEqual($"{installed.ProteinLoad:0.0##%} → {applied.ProteinLoad:0.0##%}");
        AssertThat(applied.ProteinLoad).IsEqualApprox(0.38f / 8, 0.000001f);
        session.Open(copy);
        AssertThat(session.Tree.GetNode<Label>(Path + "/Occupancy/Protein/Load").Text)
            .IsEqual($"{applied.ProteinLoad:0.0##%}");
    }

    [TestCase]
    public void FlagellarTreeKeepsAllBranchesAndLimitsSelectionToInheritedNeighbours()
    {
        using var session = new Session();
        var definition = SimulationParameters.Instance.GetOrganelleType("flagellum");
        var ancestor = new OrganelleTemplate(definition, default, 0);
        var species = (MicrobeSpecies)session.Game.GameWorld.PlayerSpecies;
        species.Morphology = species.Morphology.ChangeForm(BacterialForm.Rod);
        AssertThat(BacterialSystemLayout.FindSpace(species.Organelles, ancestor)).IsTrue();
        species.Organelles.Add(ancestor);
        species.OnEdited();
        foreach (var pattern in Enum.GetValues<FlagellarArrangement>())
        {
            ancestor.ModifiableUpgrades = new OrganelleUpgrades
            {
                CustomUpgradeData = new FlagellumUpgrades(0.3f, pattern),
            };
            var edited = ancestor.Clone();
            session.Open(edited);
            AssertThat(session.Tree.ConnectionCount).IsEqual(8);
            AssertThat(session.Tree.GetNode("Graph").GetChild(0).Name.ToString()).IsEqual(pattern.ToString());
            foreach (var target in Enum.GetValues<FlagellarArrangement>())
            {
                var node = session.Choice(target.ToString());
                AssertThat(node.Disabled).IsEqual(pattern != target &&
                    !definition.UpgradeTransitions!.Adjacent(pattern.ToString(), target.ToString()));
                AssertThat(node.Selected).IsEqual(target == pattern);
            }

            session.Close();
        }

        session.Owner.FreeBuild = true;
        session.Open(ancestor.Clone());
        foreach (var target in Enum.GetValues<FlagellarArrangement>())
            AssertThat(session.Choice(target.ToString()).Disabled).IsFalse();
    }

    [TestCase]
    public void LockedChoicesExplainTheRequiredFormAndBlockIncompatibleBodyChanges()
    {
        using var session = new Session();
        var definition = SimulationParameters.Instance.GetOrganelleType("flagellum");
        var copy = new OrganelleTemplate(definition, default, 0) { BacterialGeometry = new BacterialGeometry(default) };
        session.Open(copy);
        var lateral = session.Choice("Lateral");
        AssertThat(lateral.Disabled).IsTrue();
        var checklist = lateral.Requirements!.ToString();
        AssertThat(checklist).Contains(Localization.Translate("MORPHOLOGY_ROD"));
        AssertThat(checklist).Contains("CheckB.svg");
        AssertThat(checklist).Contains("CheckA.svg");
        var tooltip = ToolTipManager.Instance.GetToolTip<UndiscoveredOrganellesTooltip>("upgradeRequirements");
        AssertThat(lateral.IsToolTipRegistered(tooltip!)).IsTrue();
        var future = session.Choice("Amphilophotrichous");
        AssertThat(future.Disabled).IsTrue();
        AssertThat(future.Requirements!.ToString()).Contains(Localization.Translate("FLAGELLA_LOPHOTRICHOUS"));
        session.Select("Lateral");
        AssertThat(session.Component.Preview == null).IsTrue();
        session.Close();

        session.Owner.FreeBuild = true;
        session.Open(copy);
        AssertThat(session.Choice("Lateral").Disabled).IsTrue();
        AssertThat(session.Choice("Equatorial").Disabled).IsFalse();
        session.Close();
        copy.BacterialGeometry = new BacterialGeometry(default(MorphologySettings).ChangeForm(BacterialForm.Rod));
        session.Open(copy);
        session.Select("Lateral");
        session.Confirm();
        AssertThat(OrganelleUpgradeChoice.FormConflict(definition, copy.Upgrades, BacterialForm.Coccus) != null)
            .IsTrue();
        AssertThat(OrganelleUpgradeChoice.FormConflict(definition, copy.Upgrades, BacterialForm.Wave) == null)
            .IsTrue();
    }

    [TestCase]
    public void FeatureRulesReadTheSameConditionSetsAsOrganelleDiscovery()
    {
        using var session = new Session();
        var definition = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        var rule = JsonConvert.DeserializeObject<OrganelleUpgradeRule>(
            """{"UnlockConditions":[{"SpeedBelow":{"Threshold":-123}}]}""")!;
        definition.UpgradeRules.Add("pigmentRed", rule);
        try
        {
            var world = session.Game.GameWorld;
            session.Owner.Source = WorldAndPlayerDataSource.ForMicrobe(world, world.Map.CurrentPatch!,
                (MicrobeSpecies)world.PlayerSpecies, new());
            session.Open("chromatophore");
            var red = session.Choice("pigmentRed");
            AssertThat(red.Disabled).IsTrue();
            AssertThat(red.Requirements!.ToString()).Contains("123");
            AssertThat(red.Requirements!.ToString()).Contains("CheckA.svg");
            AssertThat(session.Choice("pigmentPurple").Disabled).IsFalse();
            session.Select("pigmentRed");
            AssertThat(session.Component.Preview == null).IsTrue();
            session.Close();

            // The second JSON route allows the upgrade. Both routes should remain visible.
            rule.UnlockConditions!.Add(JsonConvert.DeserializeObject<ConditionSet>(
                """{"SpeedBelow":{"Threshold":12345}}""")!);
            session.Open("chromatophore");
            red = session.Choice("pigmentRed");
            AssertThat(red.Disabled).IsFalse();
            var checklist = red.Requirements!.ToString();
            AssertThat(checklist).Contains(Localization.Translate("OR_UNLOCK_CONDITION"));
            AssertThat(checklist).Contains("CheckA.svg");
            AssertThat(checklist).Contains("CheckB.svg");
        }
        finally
        {
            definition.UpgradeRules.Remove("pigmentRed");
        }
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
        public ICellDefinition? Cell { get; set; }
        public OrganelleLayout<OrganelleTemplate>? Systems { get; set; }
        public bool FreeBuild { get; set; }
        public WorldAndPlayerDataSource? Source { get; set; }
        public bool Affordable { get; set; } = true;
        public OrganelleUpgradeActionData? Preview { get; private set; }
        public int Edits { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod!.Name)
            {
                case "get_EditedCellProperties":
                    return Cell;
                case "get_EditedCellOrganelles":
                    return Systems;
                case "get_FreeBuilding":
                    return FreeBuild;
                case "get_UnlocksDataSource":
                    return Source;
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
        public GameProperties Game => game;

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
