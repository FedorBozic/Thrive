using System;
using System.Collections.Generic;
using System.IO;
using AutoEvo;
using GdUnit4;
using Saving.Serializers;
using SharedBase.Archive;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class MulticellularSavingTests
{
    [TestCase]
    public void TestSavingMulticellularSpeciesWithMutationHistory()
    {
        var species = new MulticellularSpecies(1, "Test", "Species");
        var organelleType = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        var membraneType = SimulationParameters.Instance.GetMembrane("single");

        var cellType = new CellType(membraneType)
        {
            CellTypeName = "TestType",
        };

        cellType.ModifiableOrganelles.Add(new OrganelleTemplate(organelleType, new Hex(0, 0), 0));

        species.ModifiableCellTypes.Add(cellType);

        var workMemory1 = new List<Hex>();
        var workMemory2 = new List<Hex>();
        var cellTemplate = new CellTemplate(cellType, new Hex(0, 0), 0);
        species.ModifiableGameplayCells.AddFast(cellTemplate, workMemory1, workMemory2);

        // Ensure editor cells are generated
        var editorCells = species.ModifiableEditorCells;
        AssertThat(editorCells.Count).IsEqual(1);
        species.OnEdited();

        var playerSpecies = new MicrobeSpecies(2, "Player", "Player")
        {
            MembraneType = membraneType,
        };
        playerSpecies.Organelles.AddFast(new OrganelleTemplate(organelleType, new Hex(0, 0), 0), workMemory1,
            workMemory2);
        playerSpecies.OnEdited();

        var gameWorld = new GameWorld(new WorldGenerationSettings(), playerSpecies);
        var firstPatch = gameWorld.Map.CurrentPatch ?? throw new Exception("No patch");
        firstPatch.AddSpecies(playerSpecies, 10);
        firstPatch.AddSpecies(species, 50);
        gameWorld.RegisterAutoEvoCreatedSpecies(species);

        var runResults = new RunResults();
        runResults.AddPopulationResultForSpecies(playerSpecies, firstPatch, 100);
        runResults.AddPopulationResultForSpecies(species, firstPatch, 60);

        // Simulate auto-evo has changed the multicellular species. This is key to triggering the bug.
        runResults.AddMutationResultForSpecies(species, (Species)species.Clone(),
            new KeyValuePair<Patch, double>(firstPatch, 0));

        gameWorld.AddCurrentGenerationToHistory();

        // History contains a clone of the species from before the mutation.
        gameWorld.GenerationHistory.Add(1, new GenerationRecord(1,
            runResults.GetSpeciesRecords()));

        var manager = new ThriveArchiveManager();
        var data = new MemoryStream();
        var writer = new SArchiveMemoryWriter(data, manager, false);

        manager.OnStartNewWrite(writer);
        writer.WriteObject(gameWorld);
        manager.OnFinishWrite(writer);

        var reader = new SArchiveMemoryReader(data, manager);
        data.Position = 0;

        manager.OnStartNewRead(reader);
        var loadedWorld = reader.ReadObjectOrNull<GameWorld>();
        manager.OnFinishRead(reader);

        AssertThat(loadedWorld).IsNotNull();
        var loadedSpecies = loadedWorld!.Species[species.ID];

        AssertThat(loadedSpecies).IsNotNull();
        AssertThat(loadedSpecies).IsInstanceOf<MulticellularSpecies>();

        AssertThat(((MulticellularSpecies)loadedSpecies).ModifiableCellTypes.Count).IsEqual(1);
    }
}
