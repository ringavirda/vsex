using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Shared geometry oracle for the furnace multiblocks - iiex's cold blast furnace and
/// cupola, smex's hot blast furnace. <see cref="AssertFurnaceGeometry"/> pins offsets at angle 0;
/// <see cref="AssertFurnaceMatrix"/> pins <c>GetGlobalPos</c> at all four orientations.</summary>
public static class FurnaceLayoutRig {
  #region Role glyphs

  // The wildcard a functional cell must resolve to in the layout, per role - one source for both oracles.

  // Taps and tuyeres are cells of a furnace's hearth part, so each holds a filler.
  public const string FillerGlyph = "exlib:structurefiller";

  /// <summary>The pair of drain glyphs one furnace's drawing declares; passed in by the caller,
  /// since the shipped furnaces do not agree on them, with the glyph their tuyere cells hold.</summary>
  public readonly record struct TapGlyphs(
    string Iron,
    string? Slag,
    string Tuyere
  ) {
    /// <summary>The cold blast furnace: taps and tuyeres are fillers of its hearth part.</summary>
    public static TapGlyphs ColdBlast =>
      new(FillerGlyph, FillerGlyph, FillerGlyph);

    /// <summary>The cupola: its one tap and its tuyeres are fillers of its hearth part; no slag notch.</summary>
    public static TapGlyphs Cupola => new(FillerGlyph, null, FillerGlyph);
  }

  // Domain-wildcarded and restated as a literal, not read off production. `*:` lets a shaft cell
  // hold `iiex:furnace-chargepile` as well as `game:air`/`game:coalpile`.
  public const string ShaftGlyph = "*:@(air|coalpile|furnace-chargepile)";

  /// <summary>The crucible-floor glyph: the same three occupants as <see cref="ShaftGlyph"/> plus
  /// the hearth-metal block (<c>hearthmetal-.*</c>, a regex inside <c>@(...)</c>).</summary>
  public const string HearthGlyph =
    "*:@(air|coalpile|furnace-chargepile|hearthmetal-.*)";

  /// <summary>A reverberatory hearth's fuel-bed glyph - a required block, wildcarded over tier and
  /// facing, admitting no air.</summary>
  public const string FireboxGlyph = "iiex:furnace-firebox-*-*";

  #endregion

  #region Standing a furnace up

  /// <summary>The token a <c>side</c> variant wears in a shipped code - the single letter; accepts
  /// either spelling in.</summary>
  public static string SideToken(string side) =>
    ExOrientation.SideFromAngle(
      ExOrientation.AngleFromSide(side),
      asLetter: true
    );

  /// <summary>Points <paramref name="be"/> at a block coded <c>{blockCode}</c> with the
  /// <c>side</c> variant, then runs its rotation update to derive the structure angle.</summary>
  public static TestWorld Orient(
    BlockEntityMultiblockStructure be,
    string blockCode,
    string side
  ) {
    var world = new TestWorld();
    be.Block = TestBlocks.Configure(
      new Block(),
      blockCode,
      1,
      ("side", SideToken(side))
    );
    world.Attach(be);
    be.ApplyStructureRotation();
    return world;
  }

  /// <summary><see cref="Orient"/> plus <paramref name="def"/>'s real <c>attributes</c> on the
  /// placed block, loading its layout, oriented-part table and cell roles.</summary>
  public static TestWorld OrientWithLayout(
    BlockEntityMultiblockStructure be,
    ExBlockDef def,
    string blockCode,
    string side
  ) {
    TestWorld world = Orient(be, blockCode, side);
    if (DefinitionLayouts.Resolved(def)["attributes"] is not JObject attributes)
      throw new InvalidOperationException(
        $"Block definition '{def.Code}' has no attributes, so it carries no layout."
      );
    be.Block.Attributes = new JsonObject(attributes);
    // The angle already resolved against a block with no layout; SetStructureAngle short-circuits
    // UpdateStructureRotation only once _structure is non-null.
    be.ApplyStructureRotation();
    return world;
  }

  /// <summary>Bands every course of <paramref name="hearth"/>'s part and lines its two, as the furnace needs to form.</summary>
  public static void BandHearth(BlockEntityBlastFurnaceCold hearth) {
    for (int course = 0; course < ColdBlastHearthLayout.BandGroups; course++)
      hearth.SetBanded(course, true);
    hearth.Line(1);
    hearth.Line(2);
  }

  /// <summary>Bands every course of the top part <paramref name="top"/>, as the furnace needs to form.</summary>
  public static void BandTop(BlockEntityTunnelDoor top) {
    for (int course = 0; course < ColdBlastTopLayout.Courses; course++)
      top.Set(
        top.Pos.UpCopy(course),
        course < ColdBlastTopLayout.WideCourses
          ? CourseIron.Band
          : CourseIron.SmallBand
      );
  }

  /// <summary>Hoops every course of <paramref name="hearth"/>'s part and lines its two, as the furnace needs to form, the
  /// fillers of those courses linked to it. Call before the footprint is raised.</summary>
  public static void HoopHearth(
    TestWorld world,
    BlockEntityCupolaFurnace hearth
  ) {
    for (int course = 0; course < CupolaHearthLayout.IronCourses; course++) {
      BlockPos cell = hearth.Pos.UpCopy(course);
      foreach (BlockPos pos in hearth.Course(cell))
        if (!pos.Equals(hearth.Pos))
          world.PlaceFiller(pos, principal: hearth.Pos);
      ((ICourseIron)hearth).Set(cell, CourseIron.Hoop);
    }
    hearth.Line(1);
    hearth.Line(2);
  }

  /// <summary>Hoops and lines the cupola top <paramref name="top"/>, as the furnace needs to form, the fillers of its
  /// courses linked to it. Call before the footprint is raised.</summary>
  public static void HoopTop(TestWorld world, BlockEntityTunnelDoor top) {
    for (int course = 0; course < 4; course++) {
      BlockPos cell = top.Pos.UpCopy(course);
      foreach (BlockPos pos in top.Course(cell))
        if (!pos.Equals(top.Pos))
          world.PlaceFiller(pos, principal: top.Pos);
      top.Set(cell, CourseIron.Hoop);
    }
    top.Line(0);
  }

  /// <summary>Stands <paramref name="anchor"/> up at <paramref name="pos"/> on a real block coded
  /// <c>{blockCode}-{side}</c>, raises <paramref name="def"/>'s footprint around it and, when
  /// <paramref name="complete"/>, lets the machine complete itself.</summary>
  public static StructureRig Stand(
    BlockEntityMultiblockStructure anchor,
    ExBlockDef def,
    BlockPos pos,
    string blockCode,
    string side,
    bool complete = true
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);

    anchor.Pos = pos.Copy();
    string token = SideToken(side);
    anchor.Block = TestBlocks.Configure(
      new Block(),
      $"{blockCode}-{token}",
      1,
      ("side", token)
    );
    world.Place(anchor.Pos, anchor.Block, anchor);
    world.Attach(anchor);
    if (anchor is BlockEntityBlastFurnaceCold hearth)
      BandHearth(hearth);
    else if (anchor is BlockEntityCupolaFurnace cupola)
      HoopHearth(world, cupola);

    StructureRig rig = StructureRig.Around(
      world,
      anchor,
      def,
      AngleFromSide(side)
    );
    if (anchor is BlockEntityPuddlingFurnace)
      DefineChimneyParts(world);
    if (complete && anchor is BlockEntityPuddlingFurnace) {
      rig.Raise();
      SeatChimney(rig, side, 9, 9);
    }
    return complete ? rig.Complete() : rig.Raise();
  }

  // Before the footprint is raised: a stand-in of the same code would be found in the real block's place.
  private static void DefineChimneyParts(TestWorld world) {
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(ExpandedLib.Industry.IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in new[]
      {
        BlockPuddlingTop.Definitions("iiex").Single(),
        BlockPuddlingPull.Definitions("iiex").Single(),
      }
    )
      foreach (var variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
  }

  /// <summary>Stands a chimney of <paramref name="courses"/> courses over a puddling hearth facing
  /// <paramref name="side"/>: <paramref name="ring"/> ring courses of <paramref name="ringCode"/> from y 3, an
  /// upright tier 1 flue block in the bore of every course, and on the last a finished open top, returned, with
  /// its chain hung to a pull at the foot. <paramref name="mirrored"/> stands it over a mirrored hearth's bore.</summary>
  public static BlockEntityPuddlingTop SeatChimney(
    StructureRig rig,
    string side,
    int courses,
    int ring,
    string ringCode = "iiex:hoopedbrick-thin-fire-n",
    bool mirrored = false
  ) {
    TestWorld world = rig.World;
    int hand = mirrored ? -1 : 1;
    // Raising the footprint stands an unbuilt top on the least chimney.
    world.Accessor.SetBlock(
      0,
      rig.Cell(hand * 3, 3 + PuddlingChimney.MinCourses, -1)
    );
    Block brick = TestBlocks.Configure(new Block(), ringCode, 960);
    for (int y = 3; y < 3 + ring; y++)
      for (int x = 2; x <= 4; x++)
        for (int z = -2; z <= 0; z++)
          if ((x, z) != (3, -1))
            world.Place(rig.Cell(hand * x, y, z), brick);
    for (int y = 3; y < 3 + courses; y++)
      world.Place(rig.Cell(hand * 3, y, -1), Flue("tier1"));

    string token = SideToken(side);
    BlockPos pull = rig.Cell(hand * 3, 1, 1);
    world.Accessor.SetBlock(
      world
        .World.GetBlock(new AssetLocation($"iiex:furnace-puddlingpull-{token}"))
        .Id,
      pull
    );
    Finish((BlockEntity)world.Accessor.GetBlockEntity(pull)!);
    BlockEntityPuddlingTop top = SeatTop(rig, side, courses, mirrored);
    top.Hang(1, courses + 2);
    return top;
  }

  /// <summary>Stands a finished open chimney top, with its two filler cells, on
  /// <paramref name="courses"/> courses of a chimney <see cref="SeatChimney"/> stood.</summary>
  public static BlockEntityPuddlingTop SeatTop(
    StructureRig rig,
    string side,
    int courses,
    bool mirrored = false
  ) {
    TestWorld world = rig.World;
    int bore = mirrored ? -3 : 3;
    BlockPos principal = rig.Cell(bore, 3 + courses, -1);
    world.Accessor.SetBlock(
      world
        .World.GetBlock(
          new AssetLocation($"iiex:furnace-puddlingtop-{SideToken(side)}")
        )
        .Id,
      principal
    );
    var top = (BlockEntityPuddlingTop)world.Accessor.GetBlockEntity(principal)!;
    Finish(top);
    top.Toggle();
    world.PlaceFiller(rig.Cell(bore, 3 + courses, 0), principal: principal);
    world.PlaceFiller(rig.Cell(bore, 3 + courses, 1), principal: principal);
    return top;
  }

  /// <summary>Sets the construction of <paramref name="part"/> to its last stage.</summary>
  public static void Finish(BlockEntity part) {
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        part.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = rcc.Stages.Length - 1;
  }

  /// <summary>A flue block of <paramref name="brick"/>, upright unless <paramref name="orientation"/> says
  /// otherwise.</summary>
  public static Block Flue(string brick, string orientation = "ud") =>
    TestBlocks.Configure(
      new BlockBrickFlue(),
      $"iiex:flue-straight-{brick}-{orientation}",
      orientation == "ud" ? 962 + brick.Length : 975,
      ("orientation", orientation)
    );

  /// <summary>Replaces the rig's stand-ins in every cell the drawing marks <c>Firebox</c> with a
  /// real firebox block and a bed holding <paramref name="unitsPerCell"/> of coke, then lights
  /// them when <paramref name="lit"/>; zero units stands a lit-capable furnace up with nothing to light.
  /// A puddling furnace gets its firebox part instead, by <see cref="SeatPuddlingFirebox"/>.</summary>
  public static void LoadFireboxes(
    StructureRig rig,
    BlockEntityFireboxFurnace furnace,
    int unitsPerCell,
    string fuelCode = "game:coke",
    System.Func<BlockPos, bool>? where = null,
    bool lit = true,
    float burnTemperature = 0f,
    bool cased = true
  ) {
    Item coke = rig.World.RegisterItem(
      fuelCode,
      burnTemperature: burnTemperature
    );
    if (furnace is BlockEntityPuddlingFurnace) {
      BlockEntityPuddlingFirebox part = SeatPuddlingFirebox(
        rig,
        furnace,
        coke,
        unitsPerCell,
        where
      );
      if (cased)
        CasingRig.Complete(
          rig.World,
          (BlockEntityPuddlingFurnace)furnace,
          part
        );
      if (lit)
        furnace.TryIgnite();
      return;
    }
    foreach (BlockPos cell in furnace.FireboxCells.ToList()) {
      // A cell outside the filter still gets its real block, or the structure stops being complete; it
      // simply gets nothing in the bed.
      int units = where == null || where(cell) ? unitsPerCell : 0;
      var be = new BlockEntityFirebox { Pos = cell.Copy() };
      var bed = new BEBehaviorFuelBed(be);
      if (units > 0)
        bed.TryAdd(new ItemStack(coke, units), units);
      ReflectionHelpers.SetField(
        be,
        "Behaviors",
        new List<BlockEntityBehavior> { bed }
      );
      rig.Occupy(
        cell,
        TestBlocks.Configure(
          new Block(),
          "iiex:furnace-firebox-tier1-n",
          900,
          ("side", "north")
        ),
        be
      );
    }
    if (lit)
      furnace.TryIgnite();
  }

  /// <summary>Stands the puddling firebox part on the drawing's firebox principal with its grate and fireplace
  /// beds, and a filler naming it in each <c>Firebox</c> cell: the fireplace bed takes the units of the cell over
  /// the principal, the grate those of the other, each up to its own capacity.</summary>
  private static BlockEntityPuddlingFirebox SeatPuddlingFirebox(
    StructureRig rig,
    BlockEntityFireboxFurnace furnace,
    Item fuel,
    int unitsPerCell,
    System.Func<BlockPos, bool>? where
  ) {
    (BlockPos principal, string code) = rig.Cells.Single(c =>
      c.Wanted.StartsWith(
        "iiex:furnace-puddlingfirebox",
        StringComparison.Ordinal
      )
    );
    var part = new BlockEntityPuddlingFirebox { Pos = principal.Copy() };
    rig.World.Attach(part);
    var grate = new BEBehaviorFuelBed(part);
    var fireplace = new BEBehaviorSecondFuelBed(part);
    part.Behaviors.Add(grate);
    part.Behaviors.Add(fireplace);
    grate.Initialize(rig.World.Api, new JsonObject(new JObject()));
    fireplace.Initialize(
      rig.World.Api,
      new JsonObject(
        new JObject { ["capacity"] = BlockPuddlingFirebox.FireplaceCapacity }
      )
    );
    rig.Occupy(
      principal,
      TestBlocks.Configure(new Block(), code, 900, ("side", "north")),
      part
    );
    int id = 901;
    foreach (BlockPos cell in furnace.FireboxCells.ToList()) {
      string wanted = rig.Cells.Single(c => c.Pos.Equals(cell)).Wanted;
      rig.Occupy(
        cell,
        TestBlocks.Configure(new BlockStructureFiller(), wanted, id++),
        new BlockEntityStructureFiller { Principal = principal.Copy() }
      );
      int units = where == null || where(cell) ? unitsPerCell : 0;
      BEBehaviorFuelBed bed = cell.Equals(principal.UpCopy())
        ? fireplace
        : grate;
      if (units > 0)
        bed.TryAdd(new ItemStack(fuel, units), units);
    }
    return part;
  }

  /// <summary>Charges every column of a shaft to <paramref name="unitsPerCell"/> of
  /// <paramref name="materialCode"/>, real charge, not the rig's stand-ins. <paramref name="where"/>
  /// narrows the charge to some columns, keyed by one of that column's own cells.</summary>
  public static void LoadColumns(
    BlockEntityFurnaceCore furnace,
    int unitsPerCell,
    string materialCode = "game:coke",
    System.Func<BlockPos, bool>? where = null
  ) {
    var seen = new HashSet<(int X, int Z)>();
    foreach (BlockPos cell in furnace.ChargeableCells.ToList()) {
      Vec3i local = furnace.LocalOf(cell);
      if (!seen.Add((local.X, local.Z)) || (where != null && !where(cell)))
        continue;
      if (unitsPerCell > 0)
        furnace
          .ChargeColumnAt(local.X, local.Z)
          ?.Push(materialCode, unitsPerCell, 20f, default);
    }
    furnace.SyncChargeBlocks();
  }

  /// <summary>Puts a real crucible hearth in the furnace's one firebox cell, with
  /// <paramref name="unitsPerCell"/> of fuel in its bed, and re-runs the outlet scan. Its own
  /// helper, not <see cref="LoadFireboxes"/>: this cell's drawing requires the hearth.</summary>
  public static void SeatCrucibleHearth(
    StructureRig rig,
    BlockEntityFireboxFurnace furnace,
    int unitsPerCell,
    string fuelCode = "game:coke",
    bool lit = true
  ) {
    Item coke = rig.World.RegisterItem(fuelCode);
    foreach (BlockPos cell in furnace.FireboxCells.ToList()) {
      var be = new BlockEntityCrucibleHearth { Pos = cell.Copy() };
      var bed = new BEBehaviorFuelBed(be);
      if (unitsPerCell > 0)
        bed.TryAdd(new ItemStack(coke, unitsPerCell), unitsPerCell);
      ReflectionHelpers.SetField(
        be,
        "Behaviors",
        new List<BlockEntityBehavior> { bed }
      );
      rig.Occupy(
        cell,
        TestBlocks.Configure(
          new Block(),
          "iiex:furnace-cruciblehearth-tier1-n",
          905,
          ("side", "north")
        ),
        be
      );
    }
    ReflectionHelpers.Invoke(furnace, "ScanForOutlets");
    if (lit)
      furnace.TryIgnite();
  }

  /// <summary>Hangs a real vanilla coke-oven door in the cell the drawing marks
  /// <see cref="FurnaceCellRoles.Damper"/>, coded from what the layout wants there, and registers
  /// both of its states so <see cref="SwingDoor"/> can throw it. Returns the cell.</summary>
  public static BlockPos HangDamperDoor(
    StructureRig rig,
    BlockEntityFurnaceCore furnace,
    bool open
  ) {
    BlockPos cell = furnace.CellsWithRole(FurnaceCellRoles.Damper).Single();
    string wanted = rig.Cells.Single(c => c.Pos.Equals(cell)).Wanted;
    string side = wanted[(wanted.LastIndexOf('-') + 1)..];
    Block Door(string state, int id) =>
      TestBlocks.Configure(
        new BlockCokeOvenDoor(),
        wanted.Replace("*", state),
        id,
        ("state", state),
        ("side", side)
      );
    Block closed = Door("closed", 930);
    Block opened = Door("opened", 931);
    rig.World.Register(closed);
    rig.World.Register(opened);
    rig.Occupy(cell, open ? opened : closed);
    return cell;
  }

  /// <summary>Throws the block at <paramref name="cell"/> through its own right-click, as a player
  /// with an empty hand would.</summary>
  public static void SwingDoor(StructureRig rig, BlockPos cell) =>
    rig
      .World.GetBlock(cell)
      .OnBlockInteractStart(
        rig.World.World,
        null,
        new BlockSelection { Position = cell.Copy() }
      );

  /// <summary>The coke oven's crown lid and drawing door, in the drawing's own frame: layer 4
  /// row 2, at column 2 against <c>Origin(-2, -2)</c>. Spelled here, not read off
  /// <c>BlockEntityCokeOven</c>.</summary>
  public static readonly Vec3i[] CokeOvenLids = [new(0, 4, 0)];

  /// <summary>The coke oven's drawing doors, the chamber's.</summary>
  public static readonly Vec3i[] CokeOvenDoors = [new(0, 1, 2)];

  /// <summary>Puts a real charge lid and drawing door in each of the oven's two closure cells and
  /// returns them. <paramref name="place"/> narrows which cells get a block entity; the rest still
  /// get the block the layout requires.</summary>
  public static List<BlockEntityChargeDoor> CloseCokeOven(
    StructureRig rig,
    string side = "north",
    System.Func<Vec3i, bool>? place = null
  ) {
    var closures = new List<BlockEntityChargeDoor>();
    int angle = ExOrientation.AngleFromSide(side);
    string closureLetter = ExOrientation.RotateOrientationToken("n", angle);

    foreach (
      (Vec3i local, string type, string letter) in CokeOvenLids
        .Select(l => (l, "chargelid", closureLetter))
        .Concat(CokeOvenDoors.Select(d => (d, "cokechargedoor", closureLetter)))
    ) {
      BlockPos cell = rig.Cell(local.X, local.Y, local.Z);
      BlockEntityChargeDoor? door =
        place == null || place(local)
          ? new BlockEntityChargeDoor { Pos = cell.Copy() }
          : null;
      rig.Occupy(
        cell,
        TestBlocks.Configure(
          new Block(),
          $"iiex:furnace-{type}-{letter}",
          800,
          ("side", ExOrientation.SideFromAngle(angle))
        ),
        door
      );
      if (door != null)
        closures.Add(door);
    }
    return closures;
  }

  /// <summary>The structure angle a given side implies, derived here, not read off the machine.
  /// Delegates to <see cref="ExOrientation.AngleFromSide"/>, which accepts either spelling.</summary>
  public static int AngleFromSide(string side) =>
    ExOrientation.IsHorizontalSideWord(side)
      ? ExOrientation.AngleFromSide(side)
      : throw new ArgumentOutOfRangeException(nameof(side), side, null);

  #endregion

  #region Odd-shaped fixture layouts

  /// <summary>A cold-furnace hearth wearing a hand-drawn footprint whose
  /// <see cref="FurnaceCellRoles.Chargeable"/> volume is exactly the solid box
  /// <paramref name="min"/>..<paramref name="max"/>. An asymmetric drawing exposes a transposed
  /// derivation loop that a square shaft cannot.</summary>
  /// <param name="brick">One non-chargeable cell the furnace owns that lies outside its shaft box.</param>
  /// <remarks>The anchor sits at <c>(0,0,0)</c> and the box must not contain it; every caller's box
  /// starts at <c>y &gt;= 1</c>.</remarks>
  public static ExBlockDef ShaftBoxDef(
    Vec3i min,
    Vec3i max,
    Vec3i? brick = null
  ) {
    int xLeft = Math.Min(Math.Min(min.X, 0), brick?.X ?? 0);
    int xRight = Math.Max(Math.Max(max.X, 0), brick?.X ?? 0);
    int zTop = Math.Min(Math.Min(min.Z, 0), brick?.Z ?? 0);
    int zBottom = Math.Max(Math.Max(max.Z, 0), brick?.Z ?? 0);

    string Row(int y, int z) =>
      string.Join(
        " ",
        Enumerable
          .Range(xLeft, xRight - xLeft + 1)
          .Select(x =>
            y == 0 && x == 0 && z == 0 ? "C"
            : brick is { } b && b.X == x && b.Y == y && b.Z == z ? "#"
            : x >= min.X
            && x <= max.X
            && y >= min.Y
            && y <= max.Y
            && z >= min.Z
            && z <= max.Z
              ? "c"
            : "."
          )
      );

    string Grid(int y) =>
      string.Join(
        "\n",
        Enumerable.Range(zTop, zBottom - zTop + 1).Select(z => Row(y, z))
      );

    var builder = ExBlockDef
      .Create("iiex", "furnace")
      .MultiblockLayout(s => {
        s.Origin(xLeft, zTop)
          .Legend('C', "iiex:furnace-coldblasthearth-*")
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('c', ShaftGlyph)
          .Role('c', FurnaceCellRoles.Chargeable);

        // y = 0 carries the anchor; every level of the box carries the volume. A brick outside both still
        // needs its own level drawn.
        var levels = new SortedSet<int> { 0 };
        for (int y = min.Y; y <= max.Y; y++)
          levels.Add(y);
        if (brick is { } b)
          levels.Add(b.Y);
        foreach (int y in levels)
          s.Layer(y, Grid(y));
      });

    return builder;
  }

  /// <summary>A cold-furnace hearth wearing a two-column shaft with a stepped floor: <c>(0,0)</c> is
  /// chargeable from y=1, <c>(0,1)</c> only from y=2 with brick beneath it.</summary>
  public static ExBlockDef SteppedShaftDef() =>
    ExBlockDef
      .Create("iiex", "furnace")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "iiex:furnace-coldblasthearth-*")
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('c', ShaftGlyph)
          .Role('c', FurnaceCellRoles.Chargeable)
          .Layer(
            0,
            """
            C
            #
            """
          )
          .Layer(
            1,
            """
            c
            #
            """
          )
          .Layer(
            2,
            """
            c
            c
            """
          )
          .Layer(
            3,
            """
            c
            c
            """
          )
      );

  #endregion

  #region Layout reading

  /// <summary>Forwards to <see cref="LayoutTable.From"/>.</summary>
  public static Dictionary<Vec3i, string> LayoutOf(ExBlockDef def) =>
    LayoutTable.From(def);

  /// <summary>The authored (north-frame) cells a def's layout marks with <paramref name="role"/>,
  /// read out of the generated <c>multiblockRoles</c> attribute; empty for a layout that marks
  /// nothing.</summary>
  public static List<Vec3i> RoleCellsOf(ExBlockDef def, CellRole role) {
    JToken? roles = def.ToJson()["attributes"]?["multiblockRoles"];
    if (roles?[role.ToString()] is not JArray cells)
      return [];
    return cells
      .Select(c => new Vec3i((int)c["x"]!, (int)c["y"]!, (int)c["z"]!))
      .ToList();
  }

  /// <summary>The role names a def's layout emits, in emission order.</summary>
  public static List<string> RoleNamesOf(ExBlockDef def) =>
    def.ToJson()["attributes"]?["multiblockRoles"] is JObject roles
      ? roles.Properties().Select(p => p.Name).ToList()
      : [];

  /// <summary>Forwards to <see cref="LayoutTable.Rotated"/> - the independent half of the rotated
  /// oracle.</summary>
  public static Dictionary<Vec3i, string> RotatedLayoutOf(
    ExBlockDef def,
    int angle
  ) => LayoutTable.Rotated(def, angle);

  public static string At(Dictionary<Vec3i, string> layout, Vec3i cell) {
    Assert.True(
      layout.ContainsKey(cell),
      $"local cell {cell} is not part of the layout at all"
    );
    return layout[cell];
  }

  /// <summary>Asserts the glyph at one layout cell; both sides are formatted with
  /// <paramref name="what"/> to name the failing role.</summary>
  public static void AssertGlyph(
    Dictionary<Vec3i, string> layout,
    Vec3i cell,
    string expectedCode,
    string what
  ) =>
    Assert.Equal($"{what} -> {expectedCode}", $"{what} -> {At(layout, cell)}");

  /// <summary><see cref="AssertGlyph"/> where more than one glyph is legitimate - e.g. the shaft
  /// centre, which may read as the hearth glyph.</summary>
  public static void AssertGlyph(
    Dictionary<Vec3i, string> layout,
    Vec3i cell,
    string[] expectedCodes,
    string what
  ) {
    string actual = At(layout, cell);
    Assert.True(
      expectedCodes.Contains(actual),
      $"{what} at {cell} holds '{actual}', not one of {string.Join(" | ", expectedCodes)}"
    );
  }

  #endregion

  #region Block-entity offset reading

  public static Vec3i Cell(object be, string property) =>
    (Vec3i)ReflectionHelpers.GetProperty(be, property)!;

  public static Vec3i[] Cells(object be, string property) =>
    (Vec3i[])ReflectionHelpers.GetProperty(be, property)!;

  public static BlockPos Global(object be, Vec3i local) =>
    (BlockPos)
      ReflectionHelpers.Invoke(be, "GetGlobalPos", local.X, local.Y, local.Z)!;

  #endregion

  #region Shaft geometry

  /// <summary>The layout's chargeable cells - the shaft column the burden occupies - by the
  /// literal-glyph route, independent of the cell's own <see cref="FurnaceCellRoles.Chargeable"/>
  /// role. <paramref name="glyphs"/> is the caller's: iiex furnaces charge only
  /// <see cref="ShaftGlyph"/>.</summary>
  public static List<Vec3i> ChargeCells(
    Dictionary<Vec3i, string> layout,
    params string[] glyphs
  ) =>
    layout.Where(kv => glyphs.Contains(kv.Value)).Select(kv => kv.Key).ToList();

  /// <summary>The layout's fuel-bed cells, by the same literal-glyph route as
  /// <see cref="ChargeCells"/>.</summary>
  public static List<Vec3i> FireboxCells(Dictionary<Vec3i, string> layout) =>
    layout.Where(kv => kv.Value == FireboxGlyph).Select(kv => kv.Key).ToList();

  /// <summary>The machine's own shaft box, or null when its drawing marks no fuel cell; read off
  /// the block entity through reflection since <c>ShaftBox</c> is <c>protected</c>.</summary>
  public static (Vec3i min, Vec3i max)? ShaftBoxOf(object be) =>
    ((Vec3i, Vec3i)?)ReflectionHelpers.GetProperty(be, "ShaftBox");

  /// <summary>The machine's shaft box in world space for its placed facing - <see cref="ShaftBoxOf"/>'s
  /// two corners rotated and re-sorted per component; read off <c>ShaftBounds()</c> through
  /// reflection, which is <c>protected</c>.</summary>
  public static (BlockPos min, BlockPos max)? WorldBoxOf(object be) =>
    ((BlockPos, BlockPos)?)ReflectionHelpers.Invoke(be, "ShaftBounds");

  /// <summary>The bounding box of the authored fuel cells a def's layout marks, computed off the
  /// emitted <c>multiblockRoles</c> attribute, independent of the machine's own derivation. Null
  /// when the drawing marks neither role.</summary>
  public static (Vec3i min, Vec3i max)? AuthoredFuelBox(ExBlockDef def) {
    List<Vec3i> cells =
    [
      .. RoleCellsOf(def, FurnaceCellRoles.Chargeable),
      .. RoleCellsOf(def, FurnaceCellRoles.Firebox),
    ];
    if (cells.Count == 0)
      return null;
    return (
      new Vec3i(cells.Min(c => c.X), cells.Min(c => c.Y), cells.Min(c => c.Z)),
      new Vec3i(cells.Max(c => c.X), cells.Max(c => c.Y), cells.Max(c => c.Z))
    );
  }

  /// <summary>The furnace's shaft box is the bounding box of the fuel cells its own drawing
  /// marks, stated through two routes that share no code: the block entity's derivation, and this
  /// file's min/max over the emitted role attribute. Equality, not containment.</summary>
  public static void AssertShaftBoxIsTheDrawings(
    BlockEntityMultiblockStructure be,
    ExBlockDef def,
    string furnace
  ) {
    (Vec3i min, Vec3i max)? authored = AuthoredFuelBox(def);
    Assert.True(
      authored is not null,
      $"{furnace}: its drawing marks no Chargeable or Firebox cell at all"
    );
    Assert.Equal($"{furnace}: {authored}", $"{furnace}: {ShaftBoxOf(be)}");
  }

  #endregion

  #region The north-only oracle

  /// <summary>Checks every functional cell of a furnace against its anchor's authored layout at
  /// angle 0, where structure-local and world offsets coincide: the anchor, its tuyere(s), both
  /// taps, the shaft centre, the shaft box and any gas outlets. Every role loop but the outlets
  /// asserts non-empty.</summary>
  /// <returns>The gas-outlet cells; emptiness is the caller's to state - see
  /// <see cref="AssertNoExhaustOutlets"/>.</returns>
  public static List<Vec3i> AssertFurnaceGeometry(
    BlockEntityMultiblockStructure be,
    ExBlockDef def,
    string anchorGlyph,
    string furnace,
    TapGlyphs taps,
    string[] chargeGlyphs,
    params string[] tuyereFaces
  ) {
    Dictionary<Vec3i, string> layout = LayoutOf(def);

    // The anchor stands in its own layout, at the layout's origin.
    AssertGlyph(layout, new Vec3i(0, 0, 0), anchorGlyph, "anchor");

    // Face set is the caller's - furnaces disagree on which walls are blown.
    AssertRoleGlyphs(
      def,
      layout,
      FurnaceCellRoles.Tuyere,
      taps.Tuyere,
      "tuyere"
    );
    if (tuyereFaces.Length > 0)
      AssertConnectorFaces(def, FurnaceCellRoles.Tuyere, tuyereFaces);

    // Both drains, each its own [SingleCell] role on its own glyph and block - `T` the iron notch, `S`
    // the cinder notch. The pair is the caller's: the cupola drains the opposite hand.
    AssertRoleGlyphs(
      def,
      layout,
      FurnaceCellRoles.MetalTap,
      taps.Iron,
      "metal tap"
    );
    if (taps.Slag is { } slag)
      AssertRoleGlyphs(def, layout, FurnaceCellRoles.SlagTap, slag, "slag tap");
    else
      Assert.Empty(RoleCellsOf(def, FurnaceCellRoles.SlagTap));

    // The shaft centre stands in the burden column proper, a course above the crucible.
    AssertGlyph(layout, Cell(be, "ShaftCentre"), ShaftGlyph, "shaft centre");

    // Every Chargeable cell really is a shaft cell; the set is the caller's own furnace type.
    // iiex furnaces charge the shaft alone.
    AssertRoleGlyphs(
      def,
      layout,
      FurnaceCellRoles.Chargeable,
      chargeGlyphs,
      "chargeable"
    );
    AssertShaftBoxIsTheDrawings(be, def, furnace);

    // The crucible is drawn with its own glyph, carrying Pool where the shaft carries the burden.
    AssertRoleGlyphs(
      def,
      layout,
      FurnaceCellRoles.Pool,
      // HearthGlyph alone: every pool cell is a crucible cell.
      HearthGlyph,
      "pool"
    );

    return RoleCellsOf(def, FurnaceCellRoles.GasOutlet);
  }

  /// <summary>Every cell a def marks with <paramref name="role"/> resolves to <paramref name="glyph"/>
  /// in its own layout; asserts at least one such cell exists.</summary>
  private static void AssertRoleGlyphs(
    ExBlockDef def,
    Dictionary<Vec3i, string> layout,
    CellRole role,
    string glyph,
    string what
  ) => AssertRoleGlyphs(def, layout, role, [glyph], what);

  /// <summary>The several-codes form: every cell of <paramref name="role"/> holds one of
  /// <paramref name="glyphs"/>, and every listed glyph is used by at least one of them.</summary>
  private static void AssertRoleGlyphs(
    ExBlockDef def,
    Dictionary<Vec3i, string> layout,
    CellRole role,
    string[] glyphs,
    string what
  ) {
    List<Vec3i> cells = RoleCellsOf(def, role);
    Assert.True(cells.Count > 0, $"{def.Code}: no cell is marked {role}");

    var used = new HashSet<string>();
    foreach (Vec3i cell in cells) {
      string actual = At(layout, cell);
      Assert.True(
        glyphs.Contains(actual),
        $"{def.Code}: the {what} cell {cell} holds '{actual}', not one of "
          + string.Join(" / ", glyphs)
      );
      used.Add(actual);
    }

    foreach (string glyph in glyphs)
      Assert.True(
        used.Contains(glyph),
        $"{def.Code}: no {what} cell holds '{glyph}' - the drawing uses "
          + $"{string.Join(" / ", used)} for all {cells.Count} of them"
      );
  }

  /// <summary>The outward faces the placed <paramref name="be"/> demands across its tuyere
  /// cells, once turned to <paramref name="angle"/>: the authored set, each letter rotated. Read
  /// through the machine, not the drawing.</summary>
  private static void AssertRotatedConnectorFaces(
    BlockEntityMultiblockStructure be,
    string[] authoredFaces,
    int angle
  ) {
    var machine = (BlockEntityMultiblockStructure)be;
    var demanded = new List<string>();
    foreach (BlockPos cell in machine.CellsWithRole(FurnaceCellRoles.Tuyere))
      demanded.AddRange(
        machine
          .ConnectorFacesAt(cell)
          .Select(f => ExOrientation.TokenOf(f, asLetter: true))
      );

    string expected = string.Join(
      " ",
      authoredFaces
        .Select(f =>
          ExOrientation.SideFromAngle(
            ExOrientation.AngleFromSide(f) + angle,
            asLetter: true
          )
        )
        .OrderBy(f => f)
    );
    Assert.Equal(expected, string.Join(" ", demanded.OrderBy(f => f)));
  }

  /// <summary>The authored outward faces a def's layout demands across every cell of
  /// <paramref name="role"/>: exactly <paramref name="faces"/>, each demanded by some cell and
  /// each cell demanding one.</summary>
  public static void AssertConnectorFaces(
    ExBlockDef def,
    CellRole role,
    string[] faces
  ) {
    MultiblockConnectors connectors = MultiblockConnectors.FromAttributes(
      new JsonObject((JObject)DefinitionLayouts.Resolved(def)["attributes"]!)
    );
    List<Vec3i> cells = RoleCellsOf(def, role);
    Assert.True(cells.Count > 0, $"{def.Code}: no cell is marked {role}");

    var demanded = new List<string>();
    foreach (Vec3i cell in cells) {
      IReadOnlyList<string> at = connectors.OutwardFacesAt(
        (cell.X, cell.Y, cell.Z)
      );
      Assert.True(
        at.Count > 0,
        $"{def.Code}: the {role} cell {cell} demands no outward connector, so a node fitted "
          + "backwards there would complete the structure"
      );
      demanded.AddRange(at);
    }

    Assert.Equal(
      string.Join(" ", faces.OrderBy(f => f)),
      string.Join(" ", demanded.OrderBy(f => f))
    );
  }

  /// <summary>Pins that a furnace marks no exhaust outlet cell.</summary>
  public static void AssertNoExhaustOutlets(ExBlockDef def) {
    Assert.Empty(RoleCellsOf(def, FurnaceCellRoles.GasOutlet));
  }

  #endregion

  #region The four-orientation oracle

  /// <summary>Stands the already-oriented <paramref name="be"/> against the layout rotated to
  /// <paramref name="side"/> and checks both oracles for every functional cell: its tuyere(s),
  /// both taps, the shaft centre, its crucible floor and its gas outlets. Non-empty is asserted
  /// for every role but the outlets.</summary>
  public static void AssertFurnaceMatrix(
    BlockEntityMultiblockStructure be,
    ExBlockDef def,
    string anchorGlyph,
    string side,
    TapGlyphs taps,
    params string[] tuyereFaces
  ) {
    int angle = AngleFromSide(side);
    BlockPos pos = be.Pos;
    Dictionary<Vec3i, string> layout = RotatedLayoutOf(def, angle);

    // The anchor sits at its own layout origin, which every rotation leaves at (0,0,0).
    Assert.Equal(
      $"anchor -> {anchorGlyph}",
      $"anchor -> {At(layout, new Vec3i(0, 0, 0))}"
    );

    AssertRotatedRole(
      be,
      def,
      layout,
      angle,
      FurnaceCellRoles.Tuyere,
      taps.Tuyere,
      "tuyere"
    );
    // What turns with the furnace is the demand. Read off the placed machine, not the drawing -
    // the route completion consults.
    if (tuyereFaces.Length > 0)
      AssertRotatedConnectorFaces(be, tuyereFaces, angle);
    AssertRotatedRole(
      be,
      def,
      layout,
      angle,
      FurnaceCellRoles.MetalTap,
      taps.Iron,
      "metal tap"
    );
    if (taps.Slag is { } slag)
      AssertRotatedRole(
        be,
        def,
        layout,
        angle,
        FurnaceCellRoles.SlagTap,
        slag,
        "slag tap"
      );
    else
      Assert.Empty(be.CellsWithRole(FurnaceCellRoles.SlagTap));

    AssertRotatedCell(
      be,
      layout,
      pos,
      angle,
      Cell(be, "ShaftCentre"),
      ShaftGlyph,
      "shaft centre"
    );

    AssertRotatedRole(
      be,
      def,
      layout,
      angle,
      FurnaceCellRoles.Pool,
      // HearthGlyph alone, not the pair: every pool cell is a crucible cell.
      HearthGlyph,
      "pool"
    );
  }

  /// <summary>Every cell a def marks with <paramref name="role"/>, rotated and checked through
  /// both oracles; asserts at least one such cell exists.</summary>
  private static void AssertRotatedRole(
    BlockEntityMultiblockStructure be,
    ExBlockDef def,
    Dictionary<Vec3i, string> layout,
    int angle,
    CellRole role,
    string glyph,
    string what
  ) => AssertRotatedRole(be, def, layout, angle, role, [glyph], what);

  /// <summary>The several-codes form, for a role whose cells do not all want the same block - see
  /// the sibling <c>AssertRoleGlyphs</c> overload. The glyph is compared in its authored form:
  /// <see cref="RotatedLayoutOf"/> rotates offsets, not codes.</summary>
  private static void AssertRotatedRole(
    BlockEntityMultiblockStructure be,
    ExBlockDef def,
    Dictionary<Vec3i, string> layout,
    int angle,
    CellRole role,
    string[] glyphs,
    string what
  ) {
    List<Vec3i> cells = RoleCellsOf(def, role);
    Assert.True(cells.Count > 0, $"{def.Code}: no cell is marked {role}");

    var used = new HashSet<string>();
    foreach (Vec3i cell in cells) {
      BlockPos world = Global(be, cell);
      var worldRel = new Vec3i(
        world.X - be.Pos.X,
        world.Y - be.Pos.Y,
        world.Z - be.Pos.Z
      );
      string actual = At(layout, worldRel);
      Assert.True(
        glyphs.Contains(actual),
        $"{def.Code} @{angle}: the {what} cell {cell} holds '{actual}', not one of "
          + string.Join(" / ", glyphs)
      );
      used.Add(actual);
      AssertRotatedCell(be, layout, be.Pos, angle, cell, actual, what);
    }

    foreach (string glyph in glyphs)
      Assert.True(
        used.Contains(glyph),
        $"{def.Code} @{angle}: no {what} cell holds '{glyph}'"
      );
  }

  /// <summary>The same matrix for machines that face opposite their side variant - the +180
  /// convention. Their peripherals rotate by <c>AngleFromSide + 180</c>, derived here
  /// independently and checked against the InitForUse-rotated layout.</summary>
  /// <param name="cells">Structure-local offset and the glyph it must resolve to, per cell.</param>
  public static void AssertPlus180Matrix(
    BlockEntityMultiblockStructure be,
    ExBlockDef def,
    string anchorGlyph,
    string side,
    (Vec3i local, string glyph, string what)[] cells
  ) {
    int angle = (AngleFromSide(side) + 180) % 360;
    BlockPos pos = be.Pos;
    Dictionary<Vec3i, string> layout = RotatedLayoutOf(def, angle);

    // The anchor sits at its own layout origin, which every rotation leaves at (0,0,0).
    Assert.Equal(
      $"anchor -> {anchorGlyph}",
      $"anchor -> {At(layout, new Vec3i(0, 0, 0))}"
    );

    foreach (var (local, glyph, what) in cells)
      AssertRotatedCell(be, layout, pos, angle, local, glyph, what);
  }

  /// <summary>The two oracles for one functional cell: oracle 1 pins the angle wiring against the
  /// shared rotation math; oracle 2 pins that the resulting world cell agrees with the game-built,
  /// InitForUse-rotated layout.</summary>
  public static void AssertRotatedCell(
    object be,
    Dictionary<Vec3i, string> layout,
    BlockPos pos,
    int angle,
    Vec3i local,
    string glyph,
    string what
  ) => AssertRotatedCell(be, layout, pos, angle, local, [glyph], what);

  /// <summary>The several-codes form, for a cell more than one glyph may legitimately hold - e.g.
  /// the shaft centre, which sits on the crucible course. See <see cref="HearthGlyph"/>.</summary>
  public static void AssertRotatedCell(
    object be,
    Dictionary<Vec3i, string> layout,
    BlockPos pos,
    int angle,
    Vec3i local,
    string[] glyphs,
    string what
  ) {
    BlockPos world = Global(be, local);

    // Oracle 1 - GetGlobalPos equals the anchor plus the independently-rotated offset.
    Vec3i r = ExOrientation.RotateOffset(local, angle);
    Assert.Equal(
      new BlockPos(pos.X + r.X, pos.Y + r.Y, pos.Z + r.Z, pos.dimension),
      world
    );

    // Oracle 2 - that world cell lands an expected glyph in the rotated layout the game assembles.
    var worldRel = new Vec3i(world.X - pos.X, world.Y - pos.Y, world.Z - pos.Z);
    string actual = At(layout, worldRel);
    Assert.True(
      glyphs.Contains(actual),
      $"{what} at {worldRel} holds '{actual}', not one of {string.Join(" | ", glyphs)}"
    );
  }

  #endregion
}
