/// <summary>
///   Readonly species with microbe properties on top
/// </summary>
public interface IReadOnlyMicrobeSpecies : IReadOnlySpecies, IReadOnlyCellTypeDefinition
{
    public MorphologySettings Morphology { get; }

    public MicrobeSpecies Clone(bool cloneOrganelles);
}
