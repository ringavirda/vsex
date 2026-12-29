using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the shear leaves and where it puts it: the last cut of a bar, the place its stacks drop at and the
/// count of cuts taken.</summary>
public partial class ShearStationTests {
  // Fails when the last cut of a staged job leaves a worked-out piece in the world, hands out one product where two are left, joins
  // the two, or gives a piece heat the stock did not have (mutants: Remainder hands the piece back; the last-cut branch removed).
  [Fact]
  public void The_last_cut_of_every_shipped_staged_product_job_gives_both_pieces_and_leaves_nothing() {
    StrokeJob[] jobs =
    [
      .. Cuts()
        .Where(j =>
          j.Stage != null
          && j.Strokes <= 1
          && !j.Output.StartsWith(
            "iiex:stock-",
            System.StringComparison.Ordinal
          )
        ),
    ];
    Assert.NotEmpty(jobs);

    var offenders = new List<string>();
    foreach (StrokeJob job in jobs) {
      (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
        Shipped()
      );
      world.RegisterItem(job.Input);
      world.RegisterItem(job.Output);
      shear.TryFitBlades(Blades(world, 3), out _);
      Turning(world, pos);

      StockFormRegistry.Shared.TryGet(
        job.Input.Split(':')[1][6..],
        out StockForm? form
      );
      var stack = new ItemStack(world.GetItem(new AssetLocation(job.Input))!);
      new WorkPiece(form!, job.Stage!.Value, 0f, job.Family).ToStack(stack);
      stack.Collectible.SetTemperature(world.World, stack, 900f);

      int cuts = job.Count - 1;
      int products = 0;
      for (int cut = 1; cut <= cuts + 1; cut++) {
        world.Drops.Clear();
        float fed = stack.Collectible.GetTemperature(world.World, stack);
        if (!shear.TryCrop(stack).Accepted) {
          offenders.Add($"{job.Input}: cut {cut} of {cuts} refused");
          break;
        }
        for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
          Roll(shear, 0.25f);
        ItemStack[] made =
        [
          .. world.Drops.Where(d =>
            d.Collectible.Code.ToString() == job.Output
          ),
        ];
        ItemStack? left = world.Drops.SingleOrDefault(d =>
          d.Collectible.Code.ToString() == job.Input
        );
        products += made.Length;
        if (
          made.Length != (cut == cuts ? 2 : 1)
          || made.Any(m => m.StackSize != 1)
        )
          offenders.Add(
            $"{job.Input}: cut {cut} of {cuts} gave {made.Length} products"
          );
        foreach (ItemStack m in made) {
          float got = m.Collectible.GetTemperature(world.World, m);
          if (System.Math.Abs(got - fed) > 1f)
            offenders.Add(
              $"{job.Input}: cut {cut} product at {got} C, fed at {fed} C"
            );
        }
        if ((cut == cuts) != (left == null))
          offenders.Add(
            $"{job.Input}: cut {cut} of {cuts} "
              + (left == null ? "left nothing" : "left a piece")
          );
        if (left == null)
          break;
        stack = left;
      }
      if (products != job.Count)
        offenders.Add(
          $"{job.Input}: {products} products out, {job.Count} named"
        );
    }

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  // Fails when a shear drops what it hands out above its principal and not at the blades in the nest (mutant:
  // DropAt not overridden).
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  public void The_shear_drops_at_the_blades_at_the_height_of_the_edge(
    string orientation
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(),
      orientation: orientation
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    shear.TryCrop(Stock(world));
    Advance(shear, seconds: 14f);

    BlockPos nest = ((BlockShear)world.GetBlock(pos)).NestCell(pos);
    Assert.Equal(2, world.Spawns.Count);
    foreach ((_, Vec3d at) in world.Spawns) {
      Assert.Equal(nest.X + 0.5, at.X, 3);
      Assert.Equal(nest.Z + 0.5, at.Z, 3);
      Assert.True(at.X != pos.X + 0.5 || at.Z != pos.Z + 0.5);
      Assert.InRange(
        at.Y,
        pos.Y + ShearPieceLayout.BladeBedY / 16d,
        pos.Y + ShearPieceLayout.BladeBedY / 16d + 0.1
      );
    }
  }

  // Fails when the blades and the held piece of a broken shear fall anywhere but at the nest (mutant: DropAt not
  // overridden).
  [Fact]
  public void A_broken_shear_gives_its_blades_back_at_the_nest() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);

    shear.OnBlockBroken();

    BlockPos nest = ((BlockShear)world.GetBlock(pos)).NestCell(pos);
    (_, Vec3d at) = Assert.Single(world.Spawns);
    Assert.Equal(nest.X + 0.5, at.X, 3);
    Assert.Equal(nest.Z + 0.5, at.Z, 3);
  }

  // Fails when a run that stops after the stroke's last advance is not sent because a save or a recorder wrote the
  // bench in between (mutant: SyncStop reads the speed written by ToTreeAttributes again).
  [Fact]
  public void A_stop_between_two_ticks_is_sent_whatever_wrote_the_bench_meanwhile() {
    (TestWorld world, BlockEntityShear _, BlockPos pos) = Bladed(0f);
    var shear = new StopShear();
    world.Place(pos, world.GetBlock(pos), shear);
    world.Initialize(shear);
    PlantRcc(shear, Stages - 1);
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    shear.AdvanceStroke(0.25f);
    Stopped(world, pos);
    shear.ToTreeAttributes(new TreeAttribute());
    shear.Dirtied = 0;

    shear.AdvanceStroke(0.25f);

    Assert.Equal(1, shear.Dirtied);
    shear.AdvanceStroke(0.25f);
    Assert.Equal(1, shear.Dirtied);

    Turning(world, pos);
    shear.AdvanceStroke(0.25f);
    Stopped(world, pos);
    shear.Dirtied = 0;
    shear.AdvanceStroke(0.25f);
    Assert.Equal(1, shear.Dirtied);
  }

  // Fails when the shear does not say how many of a piece's cuts are taken (mutant: the line left out of the status).
  [Fact]
  public void The_shear_says_how_many_cuts_the_held_piece_has_had() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(count: 4)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    shear.TryCrop(Stock(world, cropped: 2));

    Assert.Contains("shear-cuts-taken", Info(shear));
    Assert.Equal(2, shear.ProductsLeft(Stock(world, cropped: 2)));
    Assert.Equal(4, shear.ProductsLeft(Stock(world)));
  }
}
