using System.Numerics;
using ExpandedLib.Motion;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ExpandedLib.Tests;

/// <summary>A machine on the motion layer: the "arm" element of its shape is a moving part that stands one block
/// east of where the shape has it.</summary>
internal class ArmedMachine : BlockEntity {
  public ArmedMachine() => Behaviors.Add(new BEBehaviorMotion(this));

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    GetBehavior<BEBehaviorMotion>().Drive(Setup(api));
  }

  protected virtual MotionSetup Setup(ICoreAPI api) =>
    new() {
      State = () =>
        new MotionState(
          [],
          [new MotionOffset("arm", Vector3.Zero, new Vector3(16f, 0f, 0f))]
        ),
      Sourced = ["arm"],
    };
}

/// <summary>Draws the arm where the shape has it and no still body at all.</summary>
internal sealed class ArmAlone : ArmedMachine {
  protected override MotionSetup Setup(ICoreAPI api) =>
    new() { Sourced = ["arm"], Hidden = () => ["base"] };
}

/// <summary>An <see cref="ArmedMachine"/> that also carries a mesh five blocks up.</summary>
internal sealed class ArmCarrying : ArmedMachine {
  protected override MotionSetup Setup(ICoreAPI api) {
    MotionSetup arm = base.Setup(api);
    var load = new MeshData(4, 6);
    for (int i = 0; i < 4; i++)
      load.AddVertex(i % 2, 5f, i / 2, 0f, 0f);
    load.AddIndices([0, 1, 2, 1, 3, 2]);
    return new() {
      State = arm.State,
      Sourced = arm.Sourced,
      Attachments = () => [new MotionAttachment(load)],
    };
  }
}
