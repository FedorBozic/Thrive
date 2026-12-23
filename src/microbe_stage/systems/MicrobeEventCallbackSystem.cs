namespace Systems;

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Arch.Core;
using Arch.System;
using Components;
using World = Arch.Core.World;

/// <summary>
///   Handles the various <see cref="MicrobeEventCallbacks"/> that are not handled directly by other systems.
///   This is mostly used just for the player
/// </summary>
[ReadsComponent(typeof(MicrobeEventCallbacks))]
[ReadsComponent(typeof(Health))]
[RunsBefore(typeof(DamageSoundSystem))]
[RunsAfter(typeof(OrganelleTickSystem))]
[RunsAfter(typeof(SpawnSystem))]
[RunsAfter(typeof(MicrobeAISystem))]
[RuntimeCost(0.25f)]
public partial class MicrobeEventCallbackSystem : BaseSystem<World, float>
{
    public MicrobeEventCallbackSystem(World world) : base(world)
    {
    }

    [Query]
    [All<WorldPosition, MicrobeEventCallbacks, MicrobeStatus>]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update(ref Health health, in Entity entity)
    {
        // Don't run callbacks for dead cells
        if (health.Dead)
            return;

        // Damage callbacks
        var damage = health.RecentDamageReceived;

        if (damage != null)
        {
            lock (damage)
            {
                ProcessDamageEvents(entity, damage);
            }
        }
    }

    private void ProcessDamageEvents(in Entity entity, List<DamageEventNotice> damageEvents)
    {
        foreach (var damageEvent in damageEvents)
        {
            if (damageEvent.DamageSource is "toxin")
            {
                // TODO: fix this, currently "toxin" is used both by microbes and chunks, as well as damage from
                // ingested toxins
                // OnNoticeMessage?.Invoke(this,
                //     new SimpleHUDMessage(Localization.Translate("NOTICE_DAMAGED_BY_ENVIRONMENTAL_TOXIN")));
            }
            else if (damageEvent.DamageSource == "atpDamage")
            {
                entity.SendNoticeIfPossible(() =>
                    new SimpleHUDMessage(Localization.Translate("NOTICE_DAMAGED_BY_NO_ATP"),
                        DisplayDuration.Short));
            }
        }
    }
}
