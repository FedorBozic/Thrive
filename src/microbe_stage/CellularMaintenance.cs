using System;

/// <summary>
///   Requested ATP per cell per second, excluding movement and reaction inputs. Adjustments are signed
///   changes in ATP/s, so every line can be summed, including across cells and HUD sampling windows.
/// </summary>
public readonly record struct CellularMaintenance(MaintenanceDemand Base, float Membrane = 0, float Environment = 0,
    float Difficulty = 0, float Colony = 0, float Attachment = 0, float OrganicTransport = 0, float PhStress = 0,
    float TemperatureStress = 0)
{
    public const string FlowSource = "OSMOREGULATION";

    public float Total => Unattached + Colony + Attachment + OrganicTransport;

    private float Unattached => Base.Total + PhStress + TemperatureStress + Membrane + Environment + Difficulty;

    public static CellularMaintenance operator +(CellularMaintenance left, CellularMaintenance right)
    {
        return new CellularMaintenance(left.Base + right.Base, left.Membrane + right.Membrane,
            left.Environment + right.Environment, left.Difficulty + right.Difficulty, left.Colony + right.Colony,
            left.Attachment + right.Attachment, left.OrganicTransport + right.OrganicTransport,
            left.PhStress + right.PhStress, left.TemperatureStress + right.TemperatureStress);
    }

    public static CellularMaintenance Calculate(MaintenanceDemand demand, MembraneType membrane, float environment,
        float difficulty, BacterialGeometry? geometry, float waterPh, float? preferredPh, float excessPermeability)
    {
        var basis = demand.Scale(Constants.ATP_COST_FOR_OSMOREGULATION);

        // Charge only the cytoplasm's leakage share. A moving cell can change water without changing layout.
        float phStress = 0;
        float temperatureStress = 0;
        if (geometry != null && demand.IonHomeostasis > 0)
        {
            float leakage = (float)(geometry.Area * geometry.IonLeakage) * Constants.ATP_COST_FOR_OSMOREGULATION;
            phStress = leakage * EnvironmentalTolerances.PhStress(waterPh,
                preferredPh ?? EnvironmentalTolerances.DefaultPh);

            // Attribute the interaction once. A more permeable membrane also leaks more under pH stress.
            temperatureStress = (leakage + phStress) * excessPermeability;
        }

        float local = basis.Total + phStress + temperatureStress;
        float covered = local * membrane.OsmoregulationFactor;
        float adapted = covered * environment;
        return new CellularMaintenance(basis, covered - local, adapted - covered, adapted * difficulty - adapted,
            PhStress: phStress, TemperatureStress: temperatureStress);
    }

    // Importers pay before catabolism, independently of membrane, difficulty and attachment modifiers.
    public static float TransportCost(int organicShare, float size)
    {
        return 0.01f * organicShare * size;
    }

    public static CellularMaintenance ForTransport(in MorphologySettings shape)
    {
        float cost = TransportCost(shape.OrganicShare, shape.RelativeVolume);
        return new CellularMaintenance(default, OrganicTransport: cost);
    }

    /// <summary>
    ///   Live cells use their current membership and completed attachment. Forecasts use adult membership
    ///   and the fraction of time attached. Only non-bacterial colonies receive the old size discount.
    /// </summary>
    public CellularMaintenance WithActivity(bool bacteria, int members, int adhesion, float fractionAttached)
    {
        float factor = members <= 1 ? 1 : bacteria ?
            BacterialMorphology.MaintenanceFactor(members) : 20.0f / (20.0f + members);
        float grouped = Unattached * factor;
        return this with
        {
            Colony = grouped - Unattached,
            Attachment = -grouped * fractionAttached * PilusStrength.MaintenanceReduction(adhesion),
        };
    }

    public CellularMaintenance Scale(float factor)
    {
        return new CellularMaintenance(Base.Scale(factor), Membrane * factor, Environment * factor, Difficulty * factor,
            Colony * factor, Attachment * factor, OrganicTransport * factor, PhStress * factor,
            TemperatureStress * factor);
    }

    public void Pay(CompoundBag compounds, float delta)
    {
        compounds.TakeCompound(Compound.ATP, Total * delta, FlowSource, true);
        compounds.FlowAccount?.RecordMaintenance(this, delta);
    }
}

/// <summary>
///   Unmodified demand of the cell body and installed machinery. Cached with the live layout and rebuilt after loading.
///   Physical organelles retain their hex cost and one-hex minimum.
/// </summary>
public readonly record struct MaintenanceDemand(float Envelope = 0, float IonHomeostasis = 0,
    float BasalCytoplasm = 0, float ProteinTurnover = 0, float Organelles = 0)
{
    public float Total => Envelope + IonHomeostasis + BasalCytoplasm + ProteinTurnover + Organelles;

    public static MaintenanceDemand operator +(MaintenanceDemand left, MaintenanceDemand right)
    {
        return new MaintenanceDemand(left.Envelope + right.Envelope, left.IonHomeostasis + right.IonHomeostasis,
            left.BasalCytoplasm + right.BasalCytoplasm, left.ProteinTurnover + right.ProteinTurnover,
            left.Organelles + right.Organelles);
    }

    public MaintenanceDemand ForLayout(BacterialGeometry? geometry)
    {
        return geometry == null ? this with { Organelles = Math.Max(1, Organelles) } : this;
    }

    public MaintenanceDemand Scale(float factor)
    {
        return new MaintenanceDemand(Envelope * factor, IonHomeostasis * factor, BasalCytoplasm * factor,
            ProteinTurnover * factor, Organelles * factor);
    }
}
