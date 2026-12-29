using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using IronIndustryExpanded.Structures.Machines.Stock;
using IronIndustryExpanded.Text.Progress;
using IronIndustryExpanded.Text.Sources;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text;

/// <summary>Registers iiex's process text sources and progress readers with the shared generator.</summary>
public static class IiexProcessText {
  /// <summary>Adds the route, pile, casting, grid build, placed part and die job sources and the shear, mill, bench stock and vice readers to
  /// <paramref name="text"/>. Run from <c>Start</c>, before the generator builds.</summary>
  /// <param name="text">The generator to register with.</param>
  /// <param name="world">The world the readers resolve recipes and dies in.</param>
  public static void Register(ProcessText text, IWorldAccessor world) {
    text.Register(new RouteTextSource());
    text.Register(new PileTextSource());
    text.Register(new CastingTextSource());
    text.Register(new GridBuildTextSource());
    text.Register(new PlacedPartTextSource());
    text.Gate("iiex:squarebar", "iiex:squarebarhalf", ItemSquareBar.FeedsPile);
    text.RegisterReader(new ShearProgressReader(world));
    text.RegisterReader(new MillProgressReader(world));
    text.RegisterReader(new BenchStockProgressReader());
    text.RegisterReader(new MachineProgressReader(world));
    text.RegisterReader(new ViceProgressReader(world));
  }
}
