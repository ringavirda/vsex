using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a broken shaft top drops of the charge its door tank holds.</summary>
[Collection("RccSettings")]
public class ShaftTopDropTests {
  private const string Charge = "game:coke";

  private static readonly Dictionary<string, ExBlockDef> Parts = new() {
    ["coldblasttop"] = BlockColdBlastTop.Definitions("iiex").Single(),
    ["cupolatop"] = BlockCupolaTop.Definitions("iiex").Single(),
  };

  public static IEnumerable<object[]> PartNames() =>
    Parts.Keys.Select(k => new object[] { k });

  private static List<(int X, int Y, int Z)> Cells(ExBlockDef def) =>
    [
      (0, 0, 0),
      .. ((JArray)def.ToJson()["attributes"]!["fillerOffsets"]!).Select(o =>
        ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!)
      ),
    ];

  /// <summary>Stands the built part, loads its tank with <paramref name="held"/> units and breaks the cell at
  /// <paramref name="offset"/> from the principal.</summary>
  /// <returns>The charge units dropped, however the game splits them, and whether the part is gone.</returns>
  private static (int Charge, bool Gone) Break(
    string part,
    (int X, int Y, int Z) offset,
    int held,
    EnumGameMode mode = EnumGameMode.Survival
  ) {
    ExBlockDef def = Parts[part];
    BreakReturnsTests.Register();
    int finished =
      def.ToJson().SelectTokens("$..properties.stages").Single().Count() - 1;
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      def,
      $"iiex:furnace-{part}-n",
      finished
    );
    BreakReturnsTests.RegisterPaid(world, def, finished);
    player.GameMode = mode;
    var door = (BlockEntityTunnelDoor)world.GetBlockEntity(pos)!;
    Assert.True(door.IsConstructed);
    if (held > 0)
      ReflectionHelpers.SetField(
        door,
        "_tank",
        new ItemStack(world.RegisterItem(Charge), held)
      );
    BlockPos cell = ExOrientation.GlobalPos(
      pos,
      offset.X,
      offset.Y,
      offset.Z,
      ((BlockShaftTop)door.Block).StructureAngle
    );
    Assert.Equal(
      offset != (0, 0, 0),
      world.Accessor.GetBlock(cell) is BlockStructureFiller
    );

    world.Accessor.BreakBlock(cell, player.Player);

    return (
      world
        .Drops.Where(s => s.Collectible.Code.ToString() == Charge)
        .Sum(s => s.StackSize),
      world.Accessor.GetBlock(pos).Id == 0
        && world.Accessor.GetBlock(cell).Id == 0
    );
  }

  // Fails when a break through the principal or through any filler cell leaves the tank's charge undropped, drops
  // it twice or drops it short.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void A_break_at_any_cell_drops_the_tank_once(string part) {
    List<(int X, int Y, int Z)> cells = Cells(Parts[part]);
    Assert.True(cells.Count > 1);

    foreach ((int X, int Y, int Z) offset in cells) {
      var (charge, gone) = Break(part, offset, 37);

      Assert.True(gone, $"{part} stands after a break at {offset}");
      Assert.Equal(37, charge);
    }
  }

  // Fails when an empty tank adds a stack, or a creative break, which spawns no block drops, drops the charge.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void An_empty_tank_and_a_creative_break_drop_no_charge(string part) {
    (int X, int Y, int Z) filler = Cells(Parts[part])[1];

    Assert.Equal(0, Break(part, filler, 0).Charge);
    Assert.Equal(0, Break(part, filler, 37, EnumGameMode.Creative).Charge);
    Assert.Equal(0, Break(part, (0, 0, 0), 37, EnumGameMode.Creative).Charge);
  }
}
