# Project overview

Thrive is an open-source evolution game. This experimental line asks whether a player can experience
the emergence of a microbial ecosystem from a simple ancestor while retaining the freedom to evolve
different strategies. The shared target is a beautiful, legible microbe stage with meaningful trade-offs.

The shared development base is `master`. Merge `8b84c3c95` combined Integration 1 with
the Godot 4.8 .NET and .NET 11 upgrade. The original `codex/main`, environment, UI and
play-area branches remain historical references. See the [checkpoint map](development_history.md),
[toolchain setup](README.md#local-toolchain) and [AGENTS.md](../../AGENTS.md).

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

Use a short-lived `codex/<task>` branch from the latest local `master` for each new implementation.
Keep ongoing work on its existing feature branch. Use the [prompt collection](thread_prompts.md)
to start a discussion without changing the checkout.

Prefer one writer at a time. Other threads can analyse identified checkpoints. Coordinate before
switching the checkout, especially while a build or experiment is running. Preserve pending work.
Commit, merge back into `master` or push only when explicitly requested.
