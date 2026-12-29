using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's sounds under <see cref="SoundUse"/>: every sound goes through ExSounds, no
/// repeating one-shot outpaces its clip, and every loaded loop is disposed when its block is removed
/// or unloaded.</summary>
[GuardOf(typeof(SoundUse), nameof(SoundUse.ShortRepeats))]
[GuardOf(typeof(SoundUse), nameof(SoundUse.DirectSounds))]
[GuardOf(typeof(SoundUse), nameof(SoundUse.UndisposedLoops))]
public class SoundUseGuards {
  // Fails when a call site repeats a sound faster than its clip, e.g. a furnace's Fire given
  // interval 5000 against its 9260 ms clip.
  [Fact]
  public void Repeating_one_shots_never_outpace_their_clips() {
    IReadOnlyList<string> files = Premise.NotEmpty(Sources(), "source files");

    Assert.Contains(
      files,
      f => File.ReadAllText(f).Contains("ExSounds.PlayThrottled(")
    );
    Assert.Empty(SoundUse.ShortRepeats(files));
  }

  // Fails when a call site plays or loads a sound past ExSounds, e.g. a block's world.PlaySoundAt,
  // whose sound then ignores .exmod sound.
  [Fact]
  public void Every_sound_goes_through_ExSounds() {
    Assert.Empty(SoundUse.DirectSounds(Sources()));
  }

  // Fails when a block entity holds an ILoadedSound itself, or an ExSoundLoop its
  // OnBlockRemoved() or OnBlockUnloaded() never disposes.
  [Fact]
  public void Loaded_loops_are_released_on_removal_and_unload() {
    Assert.Empty(
      SoundUse.UndisposedLoops(typeof(IronIndustryExpandedModSystem).Assembly)
    );
  }

  private static string[] Sources() =>
    Directory
      .EnumerateFiles(
        RepoPaths.Src("iiex"),
        "*.cs",
        SearchOption.AllDirectories
      )
      .Where(f =>
        !f.Contains("/bin/", StringComparison.Ordinal)
        && !f.Contains("/obj/", StringComparison.Ordinal)
      )
      .ToArray();
}
