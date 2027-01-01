using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>A whole hollow fire, unlit and empty, whose flue is put on and taken off by clicks.</summary>
internal sealed class HollowFireSite {
  public const string Flue = "iiex:flue";

  // One stage by one, the held tool that pays it and takes it back.
  public static readonly string[] Tools =
  [
    "game:chisel-iron",
    "iiex:trowel-iron",
    "game:wrench-iron",
  ];

  public readonly HollowFireBlockTests.Rig Rig;
  public readonly ExRightClickConstructable Rcc;

  /// <param name="rig">A fire with every stage built; one in a bare world when null.</param>
  public HollowFireSite(HollowFireBlockTests.Rig? rig = null) {
    Rig = rig ?? HollowFireBlockTests.Stand();
    Rcc = Rig.Fire.GetBehavior<ExRightClickConstructable>()!;
    // The rig sets the stage alone; the drawn elements come with a read of the tree.
    var built = new TreeAttribute();
    Rcc.ToTreeAttributes(built);
    Rcc.FromTreeAttributes(built, Rig.World.World);
    foreach (string tool in Tools)
      Known(tool).Durability = 100;
    foreach (
      string code in new[]
      {
        "game:clay-fire",
        "game:rod-iron",
        "iiex:bolt",
        "game:coke",
        "game:ingot-iron",
      }
    )
      Known(code);
    Known("game:refractorybrick-fired-tier1").Variant = new(
      new Dictionary<string, string> { ["type"] = "tier1" }
    );
    Rig.Player.GameMode = EnumGameMode.Survival;
    // A stage paid with a chisel wants a hammer in the other hand.
    Rig.Player.Entity.LeftHandItemSlot.Itemstack = Of("game:hammer-iron");
  }

  private Item Known(string code) =>
    Rig.World.World.GetItem(new AssetLocation(code))
    ?? Rig.World.RegisterItem(code);

  public ItemStack Of(string code, int count = 1) =>
    new(Rig.World.World.GetItem(new AssetLocation(code)), count);

  public void Click(string tool, bool sneak) {
    Rig.Player.Hold(Of(tool));
    Rig.Player.Entity.Controls.ShiftKey = sneak;
    Rig.Block.Clicks.Run(
      Rig.World.World,
      Rig.Player.Player,
      new BlockSelection {
        Position = Rig.Fire.Pos.Copy(),
        Face = BlockFacing.UP,
      },
      null
    );
    Rig.Player.Entity.Controls.ShiftKey = false;
  }

  public void Pay(int stages) {
    Rig.Player.Hotbar[1].Itemstack = Of("game:clay-fire", 3);
    Rig.Player.Hotbar[2].Itemstack = Of("game:refractorybrick-fired-tier1", 8);
    Rig.Player.Hotbar[3].Itemstack = Of("game:rod-iron", 4);
    Rig.Player.Hotbar[4].Itemstack = Of("iiex:bolt");
    Assert.Null(Rcc.MarkRefit(Flue).Code);
    for (int i = 0; i < stages; i++) {
      Click(Tools[i], false);
      Assert.Equal(i + 1, Rcc.RefitStagesBuilt(Flue));
    }
  }

  public Refusal Lay() =>
    Rig.Fire.TryLay(new DummySlot(Of("game:ingot-iron")), 0f, 10f);

  public Refusal Coke() => Rig.Fire.TryAddFuel(new DummySlot(Of("game:coke")));

  public void Load(TreeAttribute tree) {
    tree.SetInt("posx", Rig.Fire.Pos.X);
    tree.SetInt("posy", Rig.Fire.Pos.Y);
    tree.SetInt("posz", Rig.Fire.Pos.Z);
    Rig.Fire.FromTreeAttributes(tree, Rig.World.World);
  }

  public TreeAttribute Saved() {
    var tree = new TreeAttribute();
    Rig.Fire.ToTreeAttributes(tree);
    return tree;
  }

  public void TakeOff() {
    for (int i = Tools.Length - 1; i >= 0; i--) {
      Click(Tools[i], true);
      Assert.Equal(i, Rcc.RefitStagesBuilt(Flue));
    }
  }

  public string Pack =>
    string.Join(
      ", ",
      Rig.Player.Hotbar.Skip(1)
        .Take(9)
        .Select(s => s.Itemstack)
        .OfType<ItemStack>()
        .GroupBy(s => s.Collectible.Code.ToString())
        .Select(g => $"{g.Sum(s => s.StackSize)} {g.Key}")
        .Order()
    );

  public string[] Elements => [.. Rcc.shape.SelectiveElements!.Order()];

  public bool Draws(string path) =>
    Elements.Any(e =>
      (e.EndsWith("/*") ? e[..^2] : e) is var group
      && (path + "/").StartsWith(group + "/", StringComparison.Ordinal)
    );

  /// <summary>The boxes of a cell from the principal, in voxels of the principal's frame.</summary>
  public string[] Boxes(Vec3i at) {
    BlockPos cell = Rig.Fire.Pos.AddCopy(at.X, at.Y, at.Z);
    return
    [
      .. (
        Rig.World.Accessor.GetBlock(cell)
          .GetCollisionBoxes(Rig.World.Accessor, cell)
        ?? []
      )
        .Select(b =>
          Text([
            (at.X + b.X1) * 16,
            (at.X + b.X2) * 16,
            (at.Y + b.Y1) * 16,
            (at.Y + b.Y2) * 16,
            (at.Z + b.Z1) * 16,
            (at.Z + b.Z2) * 16,
          ])
        )
        .Order(),
    ];
  }

  public static string Text(IEnumerable<double> box) =>
    string.Join(" ", box.Select(v => Math.Round(v, 3)));
}
