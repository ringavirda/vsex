using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the shear makes comes out at the heat of the piece it cut, for every shipped job: the piece fed and
/// stroked to the end of its cut, the stacks read from what is ejected.</summary>
[Collection(ItemViewsCollection.Name)]
public class ShearHeatTests : IDisposable {
  private const float Hot = 900f;
  private const string StockPrefix = "iiex:stock-";

  public void Dispose() => GradeLadders.Shared.Clear();

  private static StrokeJob[] Jobs() => ShearStationTests.Cuts();

  private static Item Registered(TestWorld world, string code) {
    Item item = world.RegisterItem(code);
    if (code.StartsWith(StockPrefix))
      item.Attributes = new JsonObject(
        JToken.Parse($$"""{ "stockForm": "{{code[StockPrefix.Length..]}}" }""")
      );
    return item;
  }

  // The stacks the shear ejects for one stroke-through of `job` on a piece at `temperature` and `grade`.
  private static (TestWorld World, List<ItemStack> Drops) Cut(
    StrokeJob job,
    float temperature,
    int grade = 1
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) =
      ShearStationTests.Shear(ShearStationTests.Shipped());
    Item input = Registered(world, job.Input);
    Registered(world, job.Output);
    GradeCarryTests.Resolve(world);
    shear.TryFitBlades(
      ShearStationTests.Blades(world, Math.Max(1, job.MinTier)),
      out _
    );
    ShearStationTests.Turning(world, pos);

    var piece = new ItemStack(input);
    if (job.Stage is { } stage)
      new WorkPiece(
        StockFormRegistry.Shared.All[job.Input[StockPrefix.Length..]],
        stage,
        0f,
        job.Family
      ).ToStack(piece);
    Grades.Set(piece, grade);
    piece.Collectible.SetTemperature(world.World, piece, temperature, false);

    Assert.True(shear.TryCrop(piece).Accepted, job.Input);
    do
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
      ShearStationTests.Roll(shear, 0.25f);
    while (shear.BeginNextStroke());
    return (world, [.. world.Drops]);
  }

  private static IEnumerable<ItemStack> Products(
    StrokeJob job,
    IEnumerable<ItemStack> drops
  ) => drops.Where(d => d.Collectible.Code.ToString() == job.Output);

  // Fails when a product leaves at another heat than the piece cut, whole-item or staged (mutants: the carry in CompleteStroke
  // removed; the carry in Parted removed), or the remainder loses its own.
  [Fact]
  public void Every_shear_product_leaves_at_the_heat_of_the_piece_cut() {
    foreach (StrokeJob job in Jobs()) {
      (TestWorld world, List<ItemStack> drops) = Cut(job, Hot);

      ItemStack[] products = [.. Products(job, drops)];
      Assert.True(products.Length > 0, $"{job.Input} gave no {job.Output}");
      Assert.All(
        products,
        p => Assert.Equal(Hot, p.Collectible.GetTemperature(world.World, p), 1)
      );
      Assert.All(
        drops.Where(d => d.Collectible.Code.ToString() == job.Input),
        r => Assert.Equal(Hot, r.Collectible.GetTemperature(world.World, r), 1)
      );
    }
  }

  // Fails when a cold cut writes a temperature on its products (the cold check dropped), which would stop them
  // stacking with the same product made from cold stock.
  [Fact]
  public void A_cold_cut_writes_no_temperature() {
    foreach (StrokeJob job in Jobs()) {
      (_, List<ItemStack> drops) = Cut(job, 20f);

      Assert.All(
        Products(job, drops),
        p => Assert.Null(p.Attributes["temperature"])
      );
    }
  }

  // Fails when the heat carry costs the product its grade: the grade is still the piece's where both items are on
  // the ladder and plain where not, as before.
  [Fact]
  public void A_hot_cut_keeps_the_grade() {
    foreach (StrokeJob job in Jobs()) {
      (TestWorld world, List<ItemStack> drops) = Cut(job, Hot, grade: 2);

      bool both =
        GradeLadders.Shared.For(world.GetItem(new AssetLocation(job.Input)))
          is { } ladder
        && GradeLadders.Shared.For(world.GetItem(new AssetLocation(job.Output)))
          == ladder;
      Assert.All(
        Products(job, drops),
        p => Assert.Equal(both ? 2 : 1, Grades.Of(p))
      );
    }
  }

  // Fails when a product's heat is held or reset on leaving the shear (SetTemperature with the game's cooldown delay, or the
  // product made at 20): a quarter hour later 900 degrees reads 765.
  [Fact]
  public void A_product_cools_on_from_the_carried_heat() {
    foreach (StrokeJob job in Jobs()) {
      (TestWorld world, List<ItemStack> drops) = Cut(job, Hot);

      world.AdvanceHours(0.25);

      Assert.All(
        Products(job, drops),
        p =>
          Assert.Equal(
            Hot - 0.25f * 120f * (Hot / 200f),
            p.Collectible.GetTemperature(world.World, p),
            1
          )
      );
    }
  }
}
