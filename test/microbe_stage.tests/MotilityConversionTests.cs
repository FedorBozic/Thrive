using System;
using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using Environment = System.Environment;

/// <summary>
///   Compare raw Auto-Evo movement scores with sustained full input on the same live bodies.
///   Choose the motor's best local direction with the body facing straight ahead. Also test
///   ordinary forward input wherever the motor favours a different axis.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class MotilityConversionTests
{
    [TestCase("passive")]
    [TestCase("Monotrichous")]
    [TestCase("Lophotrichous")]
    [TestCase("Amphitrichous")]
    [TestCase("Amphilophotrichous")]
    [TestCase("Lateral")]
    [TestCase("Equatorial")]
    [TestCase("Peritrichous")]
    [TestCase("tilted")]
    [TestCase("dense")]
    [TestCase("mixed")]
    [TestCase("crawl1")]
    [TestCase("crawl2")]
    [TestCase("crawl5")]
    public void CompareMovement(string motor)
    {
        bool full = Environment.GetEnvironmentVariable("THRIVE_MOTILITY_TRIALS") == "conversion";
        foreach (var (label, shape) in Shapes(full))
        {
            var cell = PredationMotilityTests.Design("passive", true);
            cell.Morphology = shape;
            Equip(cell, motor);

            bool attach = motor.StartsWith("crawl", StringComparison.Ordinal);
            var flagellum = cell.Organelles.FirstOrDefault(o => o.Definition.HasMovementComponent);
            var input = flagellum == null ? Vector3.Forward : FlagellarDrive.From(flagellum).FastestDirection;
            PredationMotilityTests.MeasureLane(cell, motor, attach, input, label);
            if (full && !attach)
                PredationMotilityTests.MeasureLane(cell, motor, false, input, label, true);

            if (full && input != Vector3.Forward)
                PredationMotilityTests.MeasureLane(cell, motor + "-forward", false, Vector3.Forward, label);
        }
    }

    internal static void Equip(MicrobeSpecies cell, string motor)
    {
        if (motor.StartsWith("crawl", StringComparison.Ordinal) || motor == "mixed")
        {
            var pili = Add("pilus");
            pili.ModifiableUpgrades = new OrganelleUpgrades();
            pili.ModifiableUpgrades.SetSlider(pili.Definition.Sliders[PilusStrength.AdhesionId], 1);
            int level = motor == "mixed" ? 2 : motor[^1] - '0';
            pili.ModifiableUpgrades.SetSlider(pili.Definition.Sliders[PilusStrength.LocomotionId], level);
        }

        if (motor is "tilted" or "dense" or "mixed" || Enum.TryParse<FlagellarArrangement>(motor, out _))
        {
            var drive = motor switch
            {
                "tilted" => new FlagellumUpgrades(0.5f,
                    new FlagellarDistribution(FlagellarArrangement.Lophotrichous, 5, 75, 30)),
                "dense" => new FlagellumUpgrades(1,
                    new FlagellarDistribution(FlagellarArrangement.Peritrichous, 12, 25)),
                "mixed" => new FlagellumUpgrades(0),
                _ => new FlagellumUpgrades(0, Enum.Parse<FlagellarArrangement>(motor)),
            };
            Add("flagellum").ModifiableUpgrades = new OrganelleUpgrades { CustomUpgradeData = drive };
        }

        cell.OnEdited();
        cell.UpdateInitialCompounds();
        return;

        OrganelleTemplate Add(string name)
        {
            var component = SimulationCacheTestFixtures.CreateOrganelle(name, new Hex(4 * cell.Organelles.Count, 0));
            cell.Organelles.Add(component);
            return component;
        }
    }

    private static IEnumerable<(string Name, MorphologySettings Shape)> Shapes(bool full)
    {
        var reference = default(MorphologySettings);
        if (!full)
        {
            yield return ("Rod", reference.ChangeForm(BacterialForm.Rod));
            yield break;
        }

        foreach (var form in Enum.GetValues<BacterialForm>())
            yield return (form.ToString(), reference.ChangeForm(form));

        yield return ("small", reference with { VolumeChange = -50 });
        yield return ("large", reference with { VolumeChange = 300 });
        yield return ("long", new MorphologySettings(60, 0, 0));
        yield return ("transverse", new MorphologySettings(-60, 0, 0));
        yield return ("unpowered", reference.ChangeForm(BacterialForm.Filament) with { Undulation = 0 });
    }
}
