# Known issues and limitations

| Observation | Consequence | Check or next owner |
| --- | --- | --- |
| A dissolved sulfide dose and the corresponding cellular processing buffer represent different molecular equivalents | Changing either scale can change survival, apparent uptake and time to saturation | [Calibration audit](scientific_assumptions.md), gameplay and biology |
| A fractional density is often much less than one cell per field | Correct placement can yield long periods without encounters | Travel and chemical detection trials in dilute water |
| Extreme blooms can dominate the local water and the HUD background | A biological endpoint says little about legibility or frame cost | Compare tide pool 2404 with sparse and ordinary controls under matched settings |
| Late mutation can change a phenotype under the same ID | Joining a resource award to that census can falsely attribute carbon fixation | Record the pre-selection phenotype alongside the award |
| Many intervals used all available ecological settling passes | A stable-looking curve can reflect incomplete numerical convergence | Track local residuals and actual approach to equilibrium separately |
| Immediate growth can block useful intermediate variants | Some sunlit starts fail to establish iron phototrophy | Independent validation with weak and previously successful lineages |
| The lab, stage and editor present different clocks | Potential rates, a recent measured average and a paused sample can differ | Check basis and duration in each display |
| The current UI checklist includes hidden tutorial targets, controller focus and long labels | Some flows still need campaign coverage | [Visibility checklist](../microbe_editor_visibility.md) |
| Garden eligibility uses a proxy for attachment | Visible mats cannot be counted as independently living populations | Replace the proxy when real attachment evolves |

## Limits of the checkpoint

The [Integration 1 comparisons](verification.md) establish biological agreement for the selected worlds.
They do not validate scientific calibration, all seeds, every visual setting, late multicellularity,
controller navigation, historical save compatibility or sustained real-time performance.
The inherited UI intentionally omits membrane colour editing. The new sound design remains exploratory.

The paused fossil button could cover a reaction value, and detached history graph points survived
editor shutdown. Both were corrected during Integration 1 and checked in fresh captures. Recheck these
cases after changing HUD draw order or chart pooling.
