using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Setups;

internal sealed class SetupMovedPress : BlockEntity, IMotionSource {
  // One cell along x.
  public MotionState? Motion =>
    new(
      [],
      [new MotionOffset("Wheel", Vector3.Zero, new Vector3(16f, 0f, 0f))]
    );

  public MotionState? PreviousMotion => Motion;
}

/// <summary>A setup's machine holds the boxes of its moving parts where its entity's pose puts them, as a running
/// server does.</summary>
[Collection("Setups")]
public class SetupMovingPartTests {
  private static bool Offers(SetupScene scene, int x) {
    IBlockAccessor cells = scene.World.World.BlockAccessor;
    BlockPos cell = scene.PositionOf("press").AddCopy(x, 0, 0);
    return cells
      .GetBlock(cell)
      .GetSelectionBoxes(cells, cell)
      .Any(box => box is CuboidfWithId { Id: "wheel" });
  }

  // Fails when a setup's load leaves the layouts' moving parts at rest (mutant: no BlockLayouts.Check in
  // SetupScene.Load).
  [Fact]
  public void A_moving_control_stands_in_the_cell_its_pose_puts_it_in() {
    using SetupScene scene = SetupScene.Build(
      SetupFile.Parse(
        """
        {
          "setup": "t", "description": "d", "mods": ["setupstart", "setupcraft"], "seconds": 10, "record": {},
          "steps": [{"place": {"id": "press", "code": "setupstart:press-n", "at": [0, 0, 0]}}]
        }
        """,
        "t.json"
      ),
      [
        SetupStartsTests.Options.ModFolder("setupstart"),
        SetupStartsTests.Options.ModFolder("setupcraft"),
      ],
      null,
      w => {
        SetupStartsTests.Options.BeforeLoad!(w);
        w.RegisterClass("SetupStartPress", typeof(SetupMovedPress));
      }
    );

    Assert.True(Offers(scene, 1));
    Assert.False(Offers(scene, 0));
  }
}
