using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every render-frame handler in iiex reads its frame time through <c>ClientFrame.Dt</c>, so no
/// machine animates while the game is paused.</summary>
[GuardOf(typeof(RenderFrameTime), nameof(RenderFrameTime.Unguarded))]
public class RenderFrameTimeGuards {
  private static readonly Dictionary<string, string> Allowed = new();

  [Fact]
  public void Every_render_frame_handler_reads_its_time_through_ClientFrame() {
    string[] sources = Directory
      .GetFiles(RepoPaths.Src("iiex"), "*.cs", SearchOption.AllDirectories)
      .Where(f =>
        !f.Contains(
          $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"
        )
      )
      .ToArray();
    Premise.NotEmpty(sources, "iiex sources");

    FindingLists.Assert(
      RenderFrameTime.Unguarded(sources),
      Allowed,
      new Dictionary<string, string>(),
      f => f.Split(':')[0]
    );
  }
}
