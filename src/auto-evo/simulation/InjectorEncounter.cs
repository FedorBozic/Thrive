namespace AutoEvo;

using System;
using System.Buffers;

/// <summary>
///   Follow-ups against one wounded target. Prompt returns share the ready cycle with held
///   contacts. A delayed return can cost another strike if the target has ATP to heal.
/// </summary>
internal readonly record struct InjectorEncounter(double Held, double PromptReturn, double LateReturn, double Delay,
    double ReturnAfterDelay = 1, double KeepAim = 0)
{
    // Median maximum gap in returning seafloor pursuits was 2.58 world units.
    private const double Gap = 2.6 * SurfaceActivity.PredationSpeedScale;

    // Auto-Evo has no live ATP bag. Starting full, how long could the target maintain
    // requested propulsion before falling below both live regeneration thresholds?
    // Average over possible wound times that leave room for the cooldown in this day.
    public static double HealingFraction(PredationMovement movement, double capacity, double day)
    {
        if (capacity <= 0 || day <= Constants.HEALTH_REGENERATION_COOLDOWN)
            return 0;

        double deficit = movement.Requested - movement.Available;
        if (deficit <= 0)
            return 1;

        double threshold = Math.Min(Constants.HEALTH_REGENERATION_ATP_THRESHOLD,
            capacity * Constants.HEALTH_REGENERATION_ALTERNATIVE_ATP_FRACTION);
        double seconds = (capacity - threshold) / deficit;
        return Math.Clamp((seconds - Constants.HEALTH_REGENERATION_COOLDOWN) /
            (day - Constants.HEALTH_REGENERATION_COOLDOWN), 0, 1);
    }

    public static InjectorEncounter Estimate(double interval, double duration, double speed, double escape,
        double focus, double power, double crossing, double flow, double oneAnchored, bool targetAttached = false,
        double bankInterception = 0)
    {
        // Both following the target and turning the port require motor power. With glucose
        // alone the swimmer often lost contact while the injector was rebuilding.
        double ready = power * power;
        double held = duration > 0 && ready > 0 ? Math.Exp(-interval / (duration * ready)) : 0;
        if (speed <= 0 || focus <= 0 || power <= 0)
            return new InjectorEncounter(held, 0, 0, 0);

        // Use a normal cycle as the pursuit timescale, independent of the healing cooldown.
        // A slowing prey crossing the port can also be hit without a sustained speed advantage.
        double closing = Math.Max(0, speed - escape) * Math.Sqrt(focus);
        double travel = closing * InjectorCombat.Cycle.BaseDuration;

        // Split the uncertainty in finding the target between steering and local flow.
        // At the reference current this gives the original chance of a first return.
        double uncertainty = Gap * (1 + flow) * 0.5;
        double returned = (1 - held) * (travel + crossing * uncertainty) / (travel + uncertainty);

        // A prompt return covers the gap while the injector is rearming. Approximate
        // a missed alignment by one more pass plus the trip across the gap.
        // This is waiting time, not another discharge.
        double trip = Gap / (speed * Math.Sqrt(focus));
        double differential = flow * oneAnchored;
        double prompt = ready * Math.Min(1, interval / trip) / (1 + differential * (1 - power));
        double delay = trip + InjectorCombat.Cycle.BaseDuration / power;

        // Similar average speeds can hide repeated chances to intercept a swimmer
        // whose motors stall. Count out-and-back trips over a standard cycle, less
        // the first crossing already included above. Extra attempts take the late path.
        double extraTrips = InjectorCombat.Cycle.BaseDuration / (2 * trip) - 1;
        double late = returned * (1 - prompt);
        double keepAim = power;
        double later = 0;
        if (!targetAttached && crossing > 0 && extraTrips > 0 && oneAnchored < 1)
            later = (1 - held - returned) * (1 - oneAnchored) * (1 - Math.Pow(1 - crossing, extraTrips));

        // A bank can turn an escaping target back across the port. Only consider
        // losses left after ordinary returns. Turning back always takes extra time.
        if (bankInterception > 0)
            later += (1 - held - returned - later) * bankInterception * Math.Min(1, extraTrips + 1);

        // Only the first pass can become prompt by retaining aim on a subsequent hit.
        if (later > 0)
        {
            keepAim *= late / (late + later);
            late += later;
        }

        // A late pass signals a difficult chase. Relative drift over the extra wait
        // can spoil the next return. After a prompt hit, a hunter with enough motor
        // power can repeat its line of approach instead of lining up from scratch.
        double drift = differential * InjectorHunt.Drift * delay;
        double retry = (travel + Gap) / (travel + Gap + drift);
        return new InjectorEncounter(held, returned * prompt, late, delay, retry, keepAim);
    }

    public (double Kills, double Shots, double Waiting) Resolve(double health, double damage,
        double interval, double day, double healingFraction = 1, Protection protection = default,
        bool attached = false)
    {
        // Even a little healing can require another whole strike. Average the two
        // histories after resolving the wound, without charging the prey extra ATP.
        if (healingFraction <= 0)
            return ResolveWound(health, damage, interval, day, 0, protection, attached);

        var healed = ResolveWound(health, damage, interval, day, Constants.HEALTH_REGENERATION_RATE,
            protection, attached);
        if (healingFraction >= 1)
            return healed;

        var depleted = ResolveWound(health, damage, interval, day, 0, protection, attached);
        return (Mix(healed.Kills, depleted.Kills), Mix(healed.Shots, depleted.Shots),
            Mix(healed.Waiting, depleted.Waiting));

        double Mix(double funded, double limited) => limited + (funded - limited) * healingFraction;
    }

    private (double Kills, double Shots, double Waiting) ResolveWound(double health, double damage,
        double interval, double day, double healingRate, Protection protection, bool attached)
    {
        if (damage <= 0)
            return default;

        double first = attached ? protection.Damage : damage;
        if (first >= health)
            return (1, 1, 0);

        double healing = Heal(interval);
        double extraHealing = Heal(interval + Delay) - healing;

        // The standard day fits at most 31 strikes even with the fastest weapon.
        int limit = (int)Math.Ceiling(day / interval);
        var initial = attached ? protection.Anchored : this;
        if (limit <= 1 || healing >= first || initial.Held + initial.PromptReturn + initial.LateReturn <= 0)
            return (0, 1, 0);

        // Fixed postures need only a row indexed by delayed passes. Crawlers can also
        // change posture, so pool the larger scratch space across targets and ATP passes.
        int size = protection.Duty > 0 ? 2 * limit * limit : limit;
        if (size <= 32)
        {
            Span<(double Prompt, double Delayed)> states = stackalloc (double, double)[size];
            return Trace(states, health, damage, interval, day, healing, extraHealing, protection, attached, limit);
        }

        var buffer = ArrayPool<(double, double)>.Shared.Rent(size);
        try
        {
            return Trace(buffer.AsSpan(0, size), health, damage, interval, day, healing, extraHealing, protection,
                attached, limit);
        }
        finally
        {
            ArrayPool<(double, double)>.Shared.Return(buffer);
        }

        double Heal(double seconds) => Math.Max(0, seconds - Constants.HEALTH_REGENERATION_COOLDOWN) * healingRate;
    }

    private (double Kills, double Shots, double Waiting) Trace(Span<(double Prompt, double Delayed)> states,
        double health, double damage, double interval, double day, double healing, double extraHealing,
        Protection protection, bool attached, int limit)
    {
        int postures = protection.Duty > 0 ? 2 : 1;
        var quick = protection.Transition(interval);
        var slow = protection.Transition(interval + Delay);
        states.Clear();
        int first = attached ? 1 : 0;
        states[first * limit].Prompt = 1;
        double shots = 1;
        double waiting = 0;
        double kills = 0;
        int lastRow = first;
        int lastDelay = 0;

        // Each row represents a count of earlier protected hits and the current
        // posture. Columns count delays. Only the most recent delay affects aim.
        // A protected strike increments the count, so going backwards lets us write
        // the next strike in place without stepping on a history still to be read.
        for (int strike = 0; strike < limit && lastRow >= 0; ++strike)
        {
            int end = lastDelay;
            int top = lastRow;
            lastRow = -1;
            lastDelay = 0;
            for (int row = top; row >= 0; --row)
            {
                bool anchored = row % postures != 0;
                int defended = row / postures + (anchored ? 1 : 0);
                var sequence = anchored ? protection.Anchored : this;
                double inflicted = (strike + 1 - defended) * damage + defended * protection.Damage;
                for (int late = end; late >= 0; --late)
                {
                    int index = row * limit + late;
                    var state = states[index];
                    states[index] = default;
                    double chance = state.Prompt + state.Delayed;
                    if (chance <= 0)
                        continue;

                    double wound = inflicted - strike * healing - late * extraHealing;
                    if (wound >= health)
                    {
                        kills += chance;
                        continue;
                    }

                    double returning = state.Prompt + state.Delayed * sequence.ReturnAfterDelay;
                    double aligned = strike > 0 ? state.Prompt * sequence.KeepAim * sequence.LateReturn : 0;
                    double prompt = chance * sequence.Held + returning * sequence.PromptReturn + aligned;
                    double delayed = returning * sequence.LateReturn - aligned;
                    for (int wait = 0; wait <= 1; ++wait)
                    {
                        int delays = late + wait;
                        double next = wait == 0 ? prompt : delayed;
                        if (next <= 0 || wound <= healing + wait * extraHealing ||
                            (strike + 1) * interval + delays * Delay >= day)
                        {
                            continue;
                        }

                        shots += next;
                        waiting += next * wait * Delay;
                        var transition = wait == 0 ? quick : slow;
                        double protectedPart = next * (anchored ? transition.Keep : transition.Attach);
                        int nextRow = defended * postures;
                        int offset = nextRow * limit + delays;
                        if (wait == 0)
                        {
                            states[offset].Prompt += next - protectedPart;
                            if (protectedPart > 0)
                                states[offset + limit].Prompt += protectedPart;
                        }
                        else
                        {
                            states[offset].Delayed += next - protectedPart;
                            if (protectedPart > 0)
                                states[offset + limit].Delayed += protectedPart;
                        }

                        lastRow = Math.Max(lastRow, nextRow + (protectedPart > 0 ? 1 : 0));
                        lastDelay = Math.Max(lastDelay, delays);
                    }
                }
            }
        }

        return (kills, shots, waiting);
    }

    internal readonly record struct Protection(InjectorEncounter Anchored, double Damage, double Duty)
    {
        public (double Attach, double Keep) Transition(double gap)
        {
            if (Duty <= 0)
                return default;

            // On continuous ground a crawler can finish setup and stay protected.
            // At obstacles the AI swims clear before setting up again. Approximate
            // the two transition rates from that downtime and the protected fraction.
            const double setup = Constants.ENCRUSTATION_SETUP_SECONDS;
            if (Duty >= 1)
                return (gap >= setup ? 1 : 0, 1);

            double downtime = PilusAttachment.SwimClearSeconds + setup;
            double change = -double.ExpM1(-gap / (Duty * downtime));
            return (gap >= setup ? Duty * change : 0, 1 - (1 - Duty) * change);
        }
    }
}
