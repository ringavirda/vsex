namespace IronIndustryExpanded.Structures.Furnaces.HollowFire;

/// <summary>The hollow fire's nine construction stages (the platform, the air fittings, the fire floor, the lower
/// masonry, the framework, the walls and roof, the top course, the front plate with the posts and guides, the
/// doors) and the three of its flue: what each pays, every count read off the drawing.</summary>
public static class HollowFireBuild {
  /// <summary>Fired bricks the workbench recipe takes for the plinth and platform, stage 0.</summary>
  public const int PlatformBricks = 13;

  /// <summary>Fired bricks stages 3, 5 and 6 lay, stage 3 first.</summary>
  public const int LowerBricks = 12,
    WallBricks = 5,
    TopBricks = 3;

  /// <summary>Bolts at the port's flange and the blast valve's two joints, 4 heads each.</summary>
  public const int AirBolts = 12;

  /// <summary>Bolts of the framework: the heads on the uprights, the roof ties and the two brackets (2).</summary>
  public const int FrameBolts = 18 + 2;

  /// <summary>Rods the tie stage pays, for the back tie, the four top rods and the four end ties.</summary>
  public const int TieRods = 4;

  /// <summary>Rods of the cleaning door's two straps, pin and latch.</summary>
  public const int CleanDoorRods = 1;

  /// <summary>Bolts of the cleaning door's frame.</summary>
  public const int CleanDoorBolts = 4;

  /// <summary>Bolts at the front plate (4 heads) and the feet of the two posts (4 each).</summary>
  public const int FrontBolts = 4 + 2 * 4;

  /// <summary>Bolts of the pins: pivot, tip and hand pin on each of the two levers.</summary>
  public const int PinBolts = 2 * 3;

  /// <summary>Rods of the two levers' counterpoises, one each; the arms and prongs are forged levers.</summary>
  public const int LeverRods = 2;

  /// <summary>Forged levers of the two lever assemblies.</summary>
  public const int Levers = 2;

  /// <summary>Rods of the two leaves' rims: six drawn lengths each.</summary>
  public const int RimRods = 2 * 6;

  /// <summary>Iron plates the two leaves are faced with.</summary>
  public const int LeafPlates = 2;

  /// <summary>Chains: a lift chain and a pull chain for each leaf.</summary>
  public const int Chains = 4;

  /// <summary>Roof plates and uprights.</summary>
  public const int RoofPlates = 4,
    Uprights = 4;

  /// <summary>Fired bricks of the flue's hood.</summary>
  public const int FlueBricks = 8;

  /// <summary>Fire clay of the flue's mouth and of its hood.</summary>
  public const int FlueMouthClay = 1,
    FlueHoodClay = 2;

  /// <summary>Rods of the flue's foot bars and straps.</summary>
  public const int FlueRods = 4;

  /// <summary>Bolts of the flue: one at each foot bar's upright (2) and one at each end of the two straps (4).</summary>
  public const int FlueBolts = 2 + 4;
}
