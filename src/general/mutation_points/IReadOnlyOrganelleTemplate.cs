public interface IReadOnlyOrganelleTemplate : IReadOnlyPositionedOrganelle
{
    public Enzyme? GetActiveTargetEnzyme(string internalName);

    public float GetActiveToxicity();

    public ToxinType GetActiveToxin();

    public OrganelleTemplate Clone();
}
