namespace AutoEvo;

using System;
using System.Collections.Generic;

/// <summary>
///   A short bacterial lineage in one habitat. Each distinct donor has one local supply and
///   one intracellular store, shared by all reactions. Only the community commits withdrawals.
/// </summary>
internal static class LocalMetabolism
{
    private const int Days = 3;
    private const int StepsPerDay = 24;

    // Begin at noon like a new microbe. Preserve the existing mean enzyme flux.
    public static double[] Daylight(WorldGenerationSettings settings)
    {
        var light = new double[StepsPerDay];
        if (!settings.DayNightCycleEnabled)
        {
            Array.Fill(light, 1.0);
            return light;
        }

        if (settings.DaytimeFraction <= 0)
            return light;

        float multiplier = DayNightCycle.CalculateDayTimeMultiplier(settings.DaytimeFraction);
        float average = DayNightCycle.CalculateAverageSunlight(multiplier, settings);
        for (int i = 0; i < light.Length && average > 0; ++i)
        {
            float phase = (0.5f + (i + 0.5f) / StepsPerDay) % 1;
            light[i] = DayNightCycle.CalculatePointwiseSunlight(phase, multiplier) / average;
        }

        return light;
    }

    public static Result Estimate(List<CladeBudget.Route> routes, PatchResources resources,
        NutrientUptake transport, MicrobeSpecies carrier, SimulationCache cache, in Cell cell, double secondsPerDay)
    {
        // A cell typically uses one or two donors. Allocate nothing per interval.
        Span<Pool> pools = stackalloc Pool[HabitatResources.Compounds.Count];
        int count = 0;
        var free = new Production { LightATP = cell.LightATP };
        foreach (var route in routes)
        {
            if (route.Donor == Compound.Invalid)
            {
                free.Add(route);
                continue;
            }

            int i = 0;
            while (i < count && pools[i].Compound != route.Donor)
                ++i;

            if (i == count)
            {
                var definition = SimulationParameters.GetCompound(route.Donor);

                // Ambient requirements use their molecular recipe in amol. Their environmental
                // response is already in the route speed. They have no membrane or bag capacity.
                double conversion = (definition.Physical.AttomolesPerUnit ?? 1) /
                    (CladeBudget.AttomolesPerPicomole * SulfideSources.Volume);
                bool stored = definition.Uptake.HasValue;
                pools[count++] = new Pool(route.Donor, resources.Water[route.Donor], conversion,
                    stored ? transport.For(definition) : null,
                    stored ? cache.GetStorageCapacity(carrier, route.Donor) : 0);
            }

            pools[i].Rates.Add(route);
        }

        double day = Math.Max(1, cache.WorldSettings.DayLength);
        var result = Run(pools[..count], free, cell, resources.Daylight, day, secondsPerDay);

        // Full reserves can throttle production. Even then the rate offered for competition
        // cannot exceed transport. All users of one donor share its realised fraction.
        for (int i = 0; i < count; ++i)
        {
            double fraction = pools[i].Fraction(day * Days);
            for (int j = 0; j < routes.Count; ++j)
            {
                var route = routes[j];
                if (route.Donor == pools[i].Compound)
                    routes[j] = route with { Rate = route.Rate * fraction };
            }
        }

        routes.RemoveAll(static r => r.Rate <= 0);
        return result;
    }

    // A day supported by food has to pay both the ATP bill and replacement carbon.
    // Use the same local glucose and ATP fluxes as the time-resolved metabolism.
    internal static FoodBudget Food(double burn, double power, double maintenance, double division, double biomass,
        double seconds)
    {
        if (burn <= 0 || power <= 0)
            return default;

        double turnover = OrganicMatterFlux.Reference.Turnover;
        double demand = maintenance * seconds + division * turnover;
        if (demand <= 0)
            return default;

        double fuel = demand * burn / power;
        double glucose = fuel + MicrobeSpecies.StructuralGlucose(biomass) * turnover;
        return new FoodBudget(glucose, burn * seconds / fuel);
    }

    internal static Result Run(Span<Pool> pools, Production free, in Cell cell, ReadOnlySpan<double> daylight,
        double day, double secondsPerDay)
    {
        double dt = day / daylight.Length;
        double exchange = 1 - Math.Exp(-cell.CrossingsPerSecond * dt);
        double sugar = Math.Min(cell.InitialGlucose, cell.GlucoseCapacity);
        double atp = 0;
        double progress = 0;
        double productive = 0;
        double powered = 1;
        int divisions = 0;
        double upkeep = cell.Maintenance * dt;

        for (int step = 0; step < Days * daylight.Length; ++step)
        {
            double light = daylight[step % daylight.Length];
            double direct = free.ATP(light) * dt;
            double made = free.Glucose(light) * dt;
            double totalATP = 0;
            double totalSugar = 0;
            foreach (ref var pool in pools)
            {
                totalATP += pool.Rates.ATP(light) * dt;
                totalSugar += pool.Rates.Glucose(light) * dt;
            }

            // Only make what can be stored or used. Concurrent producers share the same space.
            double demand = Math.Max(0, upkeep + cell.ATPCapacity - atp - direct);
            double pump = totalATP > 0 ? Math.Min(1, demand / totalATP) : 0;
            double burn = cell.Yield > 0 ?
                Math.Min(cell.Catabolism * dt, Math.Max(0, demand - totalATP) / cell.Yield) : 0;
            double space = Math.Max(0, cell.GlucoseCapacity - sugar + burn - made);
            double fixation = totalSugar > 0 ? Math.Min(1, space / totalSugar) : 0;
            foreach (ref var pool in pools)
            {
                double request = pool.Rates.Demand(light, fixation, pump) * dt;
                double supplied = pool.Use(request, light, powered * exchange, dt, dt / secondsPerDay);
                made += pool.Rates.Glucose(light) * dt * fixation * supplied;
                direct += pool.Rates.ATP(light) * dt * pump * supplied;
            }

            sugar += made;
            atp += direct;
            if (cell.Yield > 0)
            {
                double remaining = Math.Max(0, upkeep + cell.ATPCapacity - atp);
                double burned = Math.Min(sugar, Math.Min(cell.Catabolism * dt, remaining / cell.Yield));
                sugar -= burned;
                atp += burned * cell.Yield;
            }

            sugar = Math.Min(cell.GlucoseCapacity, sugar);
            powered = upkeep > 0 ? Math.Min(1, atp / upkeep) : 1;
            atp = Math.Clamp(atp - upkeep, 0, cell.ATPCapacity);
            productive += powered;

            // The existing growth clock prices construction. Track one daughter in the
            // same water, without changing the opening census or copying the mother's stores.
            progress += powered * cell.Fitness * dt;
            while (progress >= 1)
            {
                ++divisions;
                --progress;
                sugar *= 0.5;
                atp *= 0.5;
                foreach (ref var pool in pools)
                    pool.Stored *= 0.5;
            }
        }

        return new Result(productive / (Days * daylight.Length), divisions, sugar, atp);
    }

    internal readonly record struct Result(double Powered, int Divisions, double Glucose, double ATP);

    internal readonly record struct FoodBudget(double GlucosePerDay, double Throughput)
    {
        // An individual can feed for at most one day. Population projections can support
        // additional cells when both turnover and the opening cohort's enzyme flux permit it.
        public double SupportedDays => Math.Min(1, Throughput);
    }

    internal readonly record struct Cell(double Catabolism, double Yield, double LightATP, double Maintenance,
        double InitialGlucose, double GlucoseCapacity, double ATPCapacity, double Fitness, double CrossingsPerSecond);

    internal struct Production
    {
        public double LightATP;

        private double atp;
        private double glucose;
        private double lightGlucose;
        private double glucoseCost;
        private double lightGlucoseCost;
        private double atpCost;
        private double lightATPCost;

        public void Add(CladeBudget.Route route)
        {
            bool light = route.Source == Compound.Sunlight;
            if (route.Direct)
            {
                (light ? ref LightATP : ref atp) += route.Rate;
                (light ? ref lightATPCost : ref atpCost) += route.InputRate;
            }
            else
            {
                (light ? ref lightGlucose : ref glucose) += route.Rate;
                (light ? ref lightGlucoseCost : ref glucoseCost) += route.InputRate;
            }
        }

        public readonly double ATP(double light) => atp + LightATP * light;
        public readonly double Glucose(double light) => glucose + lightGlucose * light;

        public readonly double Demand(double light, double fixation, double pump)
        {
            return (glucoseCost + lightGlucoseCost * light) * fixation + (atpCost + lightATPCost * light) * pump;
        }
    }

    internal struct Pool(Compound compound, NutrientField field, double conversion,
        NutrientUptake.Kinetics? curve, double capacity)
    {
        public Production Rates;
        public double Stored;
        public double Water = (field.Background - field.Prior.Mean) * (1 - field.Coverage) / conversion;
        public double Plume = (field.Inside - field.Prior.Mean) * field.Coverage / conversion;

        private double requested;
        private double used;
        private double transport;

        public readonly Compound Compound => compound;

        public readonly double Fraction(double duration)
        {
            double met = requested > 0 ? used / requested : 1;
            double rate = Rates.Demand(1, 1, 1);
            return curve != null && rate > 0 ? Math.Min(met, transport / (rate * duration)) : met;
        }

        public double Use(double demand, double light, double moved, double dt, double renewal)
        {
            double outside = 1 - field.Coverage;
            double background = field.Background * outside / conversion;
            double peak = field.Inside * field.Coverage / conversion;

            // Moving samples another part of the inhabited water. Inflow can still refill it completely.
            double incoming = (field.Background - field.Prior.Mean) * outside / conversion;
            double incomingPlume = (field.Inside - field.Prior.Mean) * field.Coverage / conversion;
            Water = Math.Min(background, Water + (incoming - Water) * moved +
                field.Diffuse * renewal / conversion);
            Plume = Math.Min(peak, Plume + (incomingPlume - Plume) * moved +
                field.Focused * renewal / conversion);

            // Weight transported solutes by the area accessible to the cell. An environmental
            // reactant draws directly from the available molecules, with no storage or transporter.
            double uptake = demand + capacity - Stored;
            double fromPlume = Water + Plume > 0 ? Plume / (Water + Plume) : 0;
            if (curve is { } kinetics)
            {
                double ordinary = kinetics.Rate(Water * conversion / outside) * outside;
                double rich = Plume > 0 ? kinetics.Rate(Plume * conversion / field.Coverage) * field.Coverage : 0;
                double limit = (ordinary + rich) * dt;
                transport += limit;
                uptake = Math.Min(uptake, limit);
                fromPlume = rich > 0 ? rich / (ordinary + rich) : 0;
            }

            double community = uptake + (field.Neighbours + field.LightNeighbours * light) * dt;
            double taken = Math.Min(Water, (1 - fromPlume) * community);
            double richTaken = Math.Min(Plume, fromPlume * community);
            Water -= taken;
            Plume -= richTaken;
            if (community > 0)
                Stored += (taken + richTaken) * (uptake / community);

            double consumed = Math.Min(demand, Stored);
            Stored = Math.Min(capacity, Stored - consumed);
            requested += demand;
            used += consumed;
            return demand > 0 ? consumed / demand : 1;
        }
    }
}
