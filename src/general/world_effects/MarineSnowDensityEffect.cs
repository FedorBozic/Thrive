using System.Collections.Generic;
using SharedBase.Archive;

/// <summary>
///   Updates the source meshes used to select a marine snow form at spawn time.
///   Retains its archive identity from the old density model.
/// </summary>
public class MarineSnowDensityEffect : IWorldEffect
{
    public const ushort SERIALIZATION_VERSION = 1;

    internal const string MarineSnowConfiguration = "marineSnow";

    private const string TemplateBiomeForMarineSnow = "mesopelagic";
    private const float DepthDifferenceForMarineSnowFalling = 10;
    private const float MarineSnowPatchBottomExtraForFalling = 200;

    private readonly HashSet<OrganelleDefinition> availableOrganelles = new();

    private readonly GameWorld targetWorld;

    public MarineSnowDensityEffect(GameWorld targetWorld)
    {
        this.targetWorld = targetWorld;
    }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.MarineSnowDensityEffect;
    public bool CanBeReferencedInArchive => false;

    public static MarineSnowDensityEffect ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new MarineSnowDensityEffect(reader.ReadObject<GameWorld>());
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(targetWorld);
    }

    public void OnRegisterToWorld()
    {
    }

    public void OnTimePassed(double elapsed, double totalTimePassed)
    {
        var templateBiome = SimulationParameters.Instance.GetBiome(TemplateBiomeForMarineSnow);
        var templateMarineSnowConfig = templateBiome.Conditions.Chunks[MarineSnowConfiguration];

        foreach (var patch in targetWorld.Map.Patches.Values)
        {
            if (patch.Biome.Chunks.TryGetValue(MarineSnowConfiguration, out var snowConfig))
                UpdateMarineSnow(patch, snowConfig, templateMarineSnowConfig);
        }
    }

    private void UpdateMarineSnow(Patch patch, ChunkConfiguration snowConfig, ChunkConfiguration templateConfig)
    {
        // Keep the source organelles as a proxy for appearance only. Imported or old particles
        // can remain after the last source dies out, in which case keep the existing meshes.
        availableOrganelles.Clear();
        CollectOrganelles(patch);

        var meshes = new List<ChunkConfiguration.ChunkScene>();
        foreach (var mesh in templateConfig.Meshes)
        {
            if (IsMeshAllowed(mesh, availableOrganelles))
                meshes.Add(mesh);
        }

        if (meshes.Count > 0)
            snowConfig.Meshes = meshes;

        // The live organic sample owns placement and payload. Also retire old saved densities
        // so the chunk template contributes no extra stock to the patch's compound totals.
        snowConfig.Density = 0;
        patch.Biome.Chunks[MarineSnowConfiguration] = snowConfig;
    }

    private void CollectOrganelles(Patch patch)
    {
        foreach (var (species, population) in patch.SpeciesInPatch)
        {
            if (population <= 0 || species is not MicrobeSpecies microbe)
                continue;

            foreach (var organelle in microbe.Organelles)
                availableOrganelles.Add(organelle.Definition);
        }

        // Retain the existing source layers for selecting the meshes of sinking debris.
        foreach (var adjacentPatch in patch.Adjacent)
        {
            if ((patch.Depth[0] - adjacentPatch.Depth[0] >= DepthDifferenceForMarineSnowFalling &&
                    adjacentPatch.Depth[1] > patch.Depth[1]) || (adjacentPatch.Depth[0] <= patch.Depth[0] &&
                    patch.Depth[1] - adjacentPatch.Depth[1] > MarineSnowPatchBottomExtraForFalling))
            {
                CollectOrganelles(adjacentPatch);
            }
        }
    }

    private bool IsMeshAllowed(ChunkConfiguration.ChunkScene chunk, HashSet<OrganelleDefinition> allowedOrganelles)
    {
        foreach (var organelle in allowedOrganelles)
        {
            // We probably don't want to need to check for upgrades here as that would get really complicated, so we
            // just check the base visuals here
            if (organelle.MatchesMarineSnow(chunk))
                return true;
        }

        return false;
    }
}
