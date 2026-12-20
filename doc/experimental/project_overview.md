# Project overview

Thrive is an open-source evolution game. This experimental line asks whether a player can experience
the emergence of a microbial ecosystem from a simple ancestor while retaining the freedom to evolve
different strategies. The shared target is a beautiful, legible microbe stage with meaningful trade-offs.

The game uses Godot 4 .NET, C#, an entity component system and native C++/Jolt. Follow
[AGENTS.md](../../AGENTS.md) and its reading routes. The local Integration 1 reference is
`codex/main`. The original environment, UI and play-area branches are preserved for provenance.
See [the checkpoint map](development_history.md).

## Decisions to preserve

- A bacterium can gain capabilities without being forced to grow by adding hexes. Morphology,
  protein allocation, expression and biochemistry determine different costs. Nucleated cells retain their layout.
- A colony consists of living cells. Increasing group size makes some attacks harder while increasing
  costs. Adhesion, attachment to rock and decorative microbial mats are three different things.
- Use local concentrations and densities. Global comparisons use equal samples across habitats.
  Avoid introducing ocean volumes or a planetary inventory solely to produce a global count.
- Keep scarcity and specialisation meaningful. An unchanged starter is allowed to lose the arms race.
  Measure wild density separately from the protected player.
- Derive visuals, labels, sounds and predictions from the relevant state. Distinguish current measurements,
  last-generation estimates and hypothetical editor previews.
- Preserve the existing DOM and particle pathways. Track whether a new energy or material source
  is already represented before crediting it to a second system.
- Keep visual changes subtle. Evaluate them in Godot under matched conditions, including dark patches.

## Working together

Prefer one writer at a time in the shared checkout. Analysis in other threads can continue against
identified checkpoints. Agree on the base before concurrent edits to shared files. Use short-lived
branches for work that needs isolation and integrate at tested milestones. Avoid replacing another
thread's work, switching the live checkout under a running job, or pushing without explicit permission.

The previous authorisations for local commits applied to Integration 1. Consult the current task for
later permissions. New chats can begin from the [prompt collection](thread_prompts.md).
