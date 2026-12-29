using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Tests;

/// <summary>A rolling mill and its drawing client twin, for the tests of the motion layer.</summary>
internal static class MotionMills {
  // Lets a client of the world tesselate and upload meshes.
  internal static void Drawable(TestWorld world) {
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
  }

  // The client twin of a completed bare mill on a still line, drawn; the first orientation unless one is named.
  internal static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    ClientTwin Twin
  ) MotionTwin(string? orientation = null) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    Drawable(world);
    ExBlockDef def = BlockRollingMill.Definitions("iiex").Single();
    Block block = world.DefineBlock(
      def,
      DefinitionCodes
        .Expand(def)
        .First(block =>
          orientation == null || block.Code.EndsWith("-" + orientation)
        )
    );
    var pos = new BlockPos(64, 64, 64);
    world.Accessor.SetBlock(block.Id, pos);
    var mill = (BlockEntityRollingMill)world.GetBlockEntity(pos)!;
    RccFake.Complete(mill);
    ClientTwin twin = ClientTwin.Stand(world, mill)[0];
    RccFake.Complete(twin.Twin);
    foreach (BlockEntity be in new[] { mill, twin.Twin })
      ReflectionHelpers.SetField(
        be,
        "_construction",
        be.GetBehavior<ExRightClickConstructable>()
      );
    twin.DrawMotion();
    return (world, mill, twin);
  }
}
