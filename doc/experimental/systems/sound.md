# Sound

**Design stage.** The earlier sound investigation reviewed the existing game and possibilities for
microscopic sound design. The proposed experimental overhaul has no implemented prototype, recordings
or measured performance yet. Existing music, effects, user settings and audio buses remain in use.

## First listening session

Compare a hydrothermal environment with a second mix heard from inside a living cell.
Use the same visual sequence, controllable levels and a quiet reference. Establish whether the
vents communicate distance and current, whether movement feels physical and whether the cell remains
audible without masking warnings. Treat the cellular perspective as artistic sonification.
Describe which features a player should be able to recognise without looking at the screen.

## Where to start

- Review the existing [music manager](../../../src/general/Jukebox.cs),
  [sound effect system](../../../src/engine/common_systems/SoundEffectSystem.cs) and
  [bus layout](../../../default_bus_layout.tres) before deciding on an architecture.
- Sample actual movement, membrane stress or measured metabolic activity when those events matter.
  Representative patch density can inform background ambience. Avoid a separate emitter for each
  decorative cell in a garden or every simulated member of a distant bloom.
- Check long quiet stretches, repeated cues, pause, zoom, entering the editor, changes of patch,
  voice counts, peak levels, mute and independent volume controls. Keep provenance and licences for
  any assets. Capture real output for comparisons.

Discuss the first listening tests before committing to a large audio architecture. See
[environmental graphics](environmental_graphics.md) and [gameplay](play_area.md) for the distinction
between a visual feature, a patch condition and a simulated event.
