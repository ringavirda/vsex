using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A large machine's still body as the cells of its footprint hand it to their chunks.</summary>
public class SectionedBodyTests {
  // A chunk corner, so a footprint lies in several chunks.
  private static readonly BlockPos Origin = new(64, 64, 64);

  public static TheoryData<string, string> Turns() {
    var data = new TheoryData<string, string>();
    foreach (string machine in new[] { "hearth", "normal", "large" })
      foreach (string side in new[] { "n", "e", "s", "w" })
        data.Add(machine, side);
    return data;
  }

  public static TheoryData<string> Machines() => ["hearth", "normal", "large"];

  // Fails when a face is handed over twice, or not at all, or by a cell away from it.
  [Theory]
  [MemberData(nameof(Turns))]
  public void Every_face_is_handed_over_once_by_a_cell_that_touches_it(
    string machine,
    string side
  ) {
    using var m = new Machine(machine, side);
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();

    Assert.True(m.Cells.Count > 1);
    Assert.True(m.Cells.Count(c => m.Faces(c) > 0) > 1);
    m.AssertBodyOnce();
    m.AssertTouching();
  }

  // Fails when a stage's redraw leaves a cell's chunk with the stage before.
  [Theory]
  [MemberData(nameof(Machines))]
  public void Each_stage_added_is_drawn_by_the_cells_of_that_stage(
    string machine
  ) {
    using var m = new Machine(machine, "n");
    m.Build(0);
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();
    m.AssertBodyOnce();

    for (int stage = 1; stage <= m.LastStage; stage++) {
      m.Build(stage);
      m.Sync();
      m.Settle(m.PrincipalChunk);
      m.AssertBodyOnce();
    }
  }

  // Fails when a change of body asks for no redraw of a chunk whose cells have lost their last face.
  [Fact]
  public void A_body_that_shrinks_leaves_no_cell_with_the_old_one() {
    // A chunk corner 3 cells along x and 5 up from the large wheel's principal: what lies past both loses every face
    // two stages before the last.
    using var m = new Machine("large", "n", new BlockPos(93, 91, 64));
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();
    m.Settle();
    BlockPos[] before = [.. m.Cells.Where(c => m.Faces(c) > 0)];

    m.Build(m.LastStage - 2);
    m.Sync();
    m.Settle(m.PrincipalChunk);

    Assert.Contains(
      before,
      was => !m.Cells.Any(c => m.SameChunk(c, was) && m.Faces(c) > 0)
    );
    m.AssertBodyOnce();
  }

  // Fails when the principal's chunk, loaded after a cell's, leaves that cell undrawn.
  [Theory]
  [MemberData(nameof(Machines))]
  public void A_cell_loaded_before_the_principal_is_drawn_once_it_comes(
    string machine
  ) {
    using var m = new Machine(machine, "n");
    m.StandFillers();
    m.DrawAll();
    Assert.All(m.Cells, c => Assert.Equal(0, m.Faces(c)));
    m.ForgetRedraws();

    m.StandPrincipal();
    m.Settle(m.PrincipalChunk);

    m.AssertBodyOnce();
  }

  // Fails when a cell's section stays in the principal's chunk after the cell's filler has come, or when the
  // principal draws for a cell whose chunk is not loaded.
  [Fact]
  public void A_cell_loaded_after_the_principal_is_drawn_once_and_never_twice() {
    using var m = new Machine("large", "n");
    BlockPos far = m.Cells.First(c => !m.SameChunk(c, Origin));
    m.World.UnloadChunkAt(far);
    m.StandPrincipal();
    m.DrawAll();
    Assert.True(m.Handed().Count < m.Body().Count);
    Assert.DoesNotContain(m.Handed(), f => m.Body().IndexOf(f) < 0);

    m.World.LoadChunkAt(far);
    m.StandFillers();
    m.Settle(m.Cells.Where(c => !m.SameChunk(c, Origin)).ToArray());

    m.AssertBodyOnce();
  }

  // Fails when a cell the principal drew for want of its filler stays there once the filler has drawn it.
  [Fact]
  public void A_cell_the_principal_drew_is_given_up_when_its_filler_draws() {
    using var m = new Machine("large", "n");
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();
    m.Settle();
    BlockPos far = m.Cells.First(c =>
      !m.SameChunk(c, Origin) && m.Faces(c) > 0
    );
    m.SetPrincipalKnown(far, false);
    m.DrawAll();
    m.AssertBodyOnce();

    m.SetPrincipalKnown(far, true);
    m.Settle(far);

    m.AssertBodyOnce();
  }

  // Fails when a principal that comes back asks for no redraw of the other chunks.
  [Theory]
  [MemberData(nameof(Machines))]
  public void A_principal_unloaded_and_back_leaves_no_hole_and_no_double(
    string machine
  ) {
    using var m = new Machine(machine, "n");
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();
    m.Settle();

    m.DropPrincipal();
    m.Draw(m.Cells.Where(c => !m.SameChunk(c, Origin)).ToArray());
    Assert.Empty(m.Handed());

    m.StandPrincipal();
    m.Settle(m.PrincipalChunk);

    m.AssertBodyOnce();
  }

  // Fails when a broken machine leaves a filler, or a cell that still hands over a section.
  [Theory]
  [MemberData(nameof(Machines))]
  public void A_broken_machine_hands_over_nothing(string machine) {
    using var m = new Machine(machine, "n");
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();

    m.Break();

    Assert.All(m.Cells, c => Assert.Null(m.World.GetBlockEntity(c)));
    m.Draw(m.Cells.Where(c => c != Origin).ToArray());
    Assert.Empty(m.Handed());
  }

  // Fails when drawing an unchanged body again asks for another chunk's redraw.
  [Theory]
  [MemberData(nameof(Machines))]
  public void A_body_drawn_again_asks_for_no_redraw(string machine) {
    using var m = new Machine(machine, "n");
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();
    m.Settle();

    m.DrawAll();

    Assert.Equal(0, m.World.QueuedMainThreadTasks);
  }

  // Fails when a filler's draw records the principal's key: the change it saw first then marks no redraw.
  [Theory]
  [InlineData("puddling")]
  [InlineData("heating")]
  public void A_state_a_filler_draws_first_still_redraws_the_principal(
    string machine
  ) {
    using var m = new Machine(machine, "n");
    m.StandFillers();
    m.StandPrincipal();
    m.DrawAll();
    m.Settle();

    m.Change(m.Twin);
    m.Draw([.. m.Cells.Where(c => c != Origin)]);
    m.ForgetRedraws();
    m.Change(m.Server);
    m.Server.MarkDirty();
    m.Sync();

    Assert.True(m.World.TakeRedrawMark(Origin));
  }

  // A machine placed by its block on the server, with client twins stood for its cells, and what each cell last
  // handed to its chunk.
  private sealed class Machine : IDisposable {
    internal TestWorld World { get; } = new();

    internal List<BlockPos> Cells { get; }

    internal int LastStage { get; }

    private readonly BlockPos _at;
    internal BlockEntity Server { get; }
    private readonly Block _block;
    private readonly Dictionary<BlockPos, ClientTwin> _twins = [];
    private readonly Dictionary<BlockPos, List<MeshData>> _chunks = [];

    internal Machine(string machine, string side, BlockPos? at = null) {
      _at = at ?? Origin;
      World.RegisterClasses(
        typeof(IronIndustryExpandedModSystem).Assembly,
        typeof(BEBehaviorMotion).Assembly,
        typeof(IndustryModule).Assembly
      );
      World.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
      World.RegisterClass(
        "BlockEntityInteract",
        typeof(BlockBehaviorBlockEntityInteract)
      );
      var power = new MechanicalPowerMod();
      World.Mods.Register(power);
      power.Start(World.Api);
      IndustryModule.RegisterNetworkTypes(World.Networks);
      World.ClientTesselates = true;
      Define(
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single()
      );
      (ExBlockDef def, string ending) = machine switch {
        "hearth" => (
          BlockColdBlastHearth.Definitions("iiex").Single(),
          $"coldblasthearth-{side}"
        ),
        "puddling" => (
          BlockPuddlingHearth.Definitions("iiex").Single(),
          $"puddlinghearth-{side}"
        ),
        "heating" => (
          BlockHeatingHearth.Definitions("iiex").Single(),
          $"heatinghearth-{side}"
        ),
        _ => (
          BlockBreastWheel
            .Definitions("iiex")
            .ElementAt(machine == "large" ? 1 : 0),
          $"-{machine}-cream-{side}"
        ),
      };
      DefinitionCodes.Registered code = DefinitionCodes
        .Expand(def)
        .First(c => c.Code.EndsWith(ending));
      _block = World.DefineBlock(def, code);
      World.Accessor.SetBlock(_block.Id, _at);
      _block.OnBlockPlaced(World.World, _at);
      Server = World.GetBlockEntity(_at)!;
      Cells =
      [
        _at,
        .. MegablockFootprint
          .Of(_block)!
          .ReservedCellsAt(World.World, _at)
          .Select(c => c.Pos)
          .Where(p => !p.Equals(_at)),
      ];
      if (machine != "heating") {
        RccFake.Complete(Server);
        LastStage = Construction(Server).CurrentCompletedStage;
      }
    }

    public void Dispose() => World.Dispose();

    private void Define(ExBlockDef def) {
      foreach (
        DefinitionCodes.Registered variant in DefinitionCodes.Expand(def)
      )
        World.DefineBlock(def, variant);
    }

    private static ExRightClickConstructable Construction(BlockEntity be) =>
      be.GetBehavior<ExRightClickConstructable>()!;

    internal BlockEntity Twin => _twins[_at].Twin;

    // Moves what the hearth draws, on one side only: a stage back, or a billet laid in the centre row.
    internal void Change(BlockEntity be) {
      if (be is BlockEntityHeatingHearth)
        ((ItemStack?[])ReflectionHelpers.GetField(be, "_rows")!)[
          (int)Structures.Furnaces.Heating.HearthRows.Row.Centre
        ] = new ItemStack(World.RegisterItem("iiex:caststock-billet-iron"));
      else
        Construction(be).Construction.CurrentCompletedStage = LastStage - 1;
    }

    internal bool SameChunk(BlockPos a, BlockPos b) =>
      a.X >> 5 == b.X >> 5 && a.Y >> 5 == b.Y >> 5 && a.Z >> 5 == b.Z >> 5;

    internal BlockPos[] PrincipalChunk =>
      [.. Cells.Where(c => SameChunk(c, _at))];

    internal void Build(int stage) {
      var rcc = Server.GetBehavior<ExRightClickConstructable>()!;
      rcc.Construction.CurrentCompletedStage = stage;
      Server.MarkDirty();
    }

    internal void Sync() => Assert.True(_twins[_at].Sync());

    // A filler that has yet to receive its principal, or has.
    internal void SetPrincipalKnown(BlockPos cell, bool known) {
      BlockPos? at = known ? _at : null;
      ((BlockEntityStructureFiller)_twins[cell].Twin).Principal = at;
      ((BlockEntityStructureFiller)World.GetBlockEntity(cell)!).Principal = at;
    }

    internal void StandFillers() {
      BlockPos[] cells = [.. Cells.Where(c => !c.Equals(_at))];
      ClientTwin[] stood = ClientTwin.Stand(
        World,
        [.. cells.Select(c => World.GetBlockEntity(c)!)]
      );
      for (int i = 0; i < cells.Length; i++)
        _twins[cells[i]] = stood[i];
    }

    internal void StandPrincipal() =>
      _twins[_at] = ClientTwin.Stand(World, Server)[0];

    // The principal's chunk gone: its entity, and what its cells had handed over with it.
    internal void DropPrincipal() {
      World.ReleaseClientTwin(Twin);
      _twins.Remove(_at);
      foreach (BlockPos cell in PrincipalChunk)
        _chunks.Remove(cell);
    }

    internal void Break() {
      _block.OnBlockRemoved(World.World, _at);
      World.Accessor.SetBlock(0, _at);
      World.ReleaseClientTwin(Twin);
      _twins.Remove(_at);
      _chunks.Clear();
    }

    internal void Draw(params BlockPos[] cells) {
      foreach (BlockPos cell in cells) {
        var meshes = new List<MeshData>();
        if (_twins.TryGetValue(cell, out ClientTwin? twin)) {
          var pool = Substitute.For<ITerrainMeshPool>();
          pool.When(p => p.AddMeshData(Arg.Any<MeshData>(), Arg.Any<int>()))
            .Do(call => meshes.Add(call.Arg<MeshData>()));
          BodySections.Principal? pass = cell.Equals(_at)
            ? BodySections.Principal.Begin(twin.Twin.Api.World, cell, _block)
            : null;
          twin.Twin.OnTesselation(
            pool,
            ((ICoreClientAPI)twin.Twin.Api).Tesselator
          );
          if (pass != null) {
            // What the patched tesselator does with each mesh the principal adds.
            for (int i = meshes.Count - 1; i >= 0; i--) {
              MeshData mesh = meshes[i];
              float[]? transform = null;
              if (pass.Cut(ref mesh, ref transform))
                meshes[i] = mesh;
              else
                meshes.RemoveAt(i);
            }
            pass.End();
          }
        }
        _chunks[cell] = meshes;
      }
    }

    internal void DrawAll() => Draw([.. Cells]);

    // The marks the placement left, which a chunk drawn since has used up.
    internal void ForgetRedraws() =>
      Cells.ForEach(c => World.TakeRedrawMark(c));

    // Draws the given cells, then whatever is asked to be redrawn, until nothing is: the game redraws whole chunks.
    internal void Settle(params BlockPos[] cells) {
      var tasks =
        (List<Action>)ReflectionHelpers.GetField(World, "_mainThreadTasks")!;
      Draw(cells);
      for (int round = 0; round < 4; round++) {
        foreach (Action task in tasks.ToList()) {
          tasks.Remove(task);
          task();
        }
        BlockPos[] marked = [.. Cells.Where(c => World.TakeRedrawMark(c))];
        if (marked.Length == 0 && tasks.Count == 0)
          return;
        Draw([.. Cells.Where(c => marked.Any(m => SameChunk(c, m)))]);
      }
      Assert.Fail("The redraws do not come to rest.");
    }

    internal int Faces(BlockPos cell) =>
      _chunks.TryGetValue(cell, out List<MeshData>? meshes)
        ? meshes.Where(Solid).Sum(m => m.VerticesCount / 4)
        : 0;

    private static bool Solid(MeshData mesh) =>
      mesh.RenderPassesAndExtraBits?.Take(mesh.RenderPassCount)
        .Contains((short)EnumChunkRenderPass.Liquid) != true;

    private static string Face(MeshData mesh, int face, BlockPos cell) =>
      string.Join(
        ";",
        Enumerable
          .Range(face * 4, 4)
          .Select(v =>
            FormattableString.Invariant(
              $"{mesh.xyz[v * 3] + cell.X - Origin.X:0.00},{mesh.xyz[v * 3 + 1] + cell.Y - Origin.Y:0.00},{mesh.xyz[v * 3 + 2] + cell.Z - Origin.Z:0.00},{mesh.Uv[v * 2]:0.0000},{mesh.Uv[v * 2 + 1]:0.0000},{mesh.Flags[v]},{BitConverter.ToInt32(mesh.Rgba, v * 4)}"
            )
          )
      );

    internal List<string> Handed() =>
      [
        .. _chunks
          .SelectMany(c =>
            c.Value.Where(Solid)
              .SelectMany(m =>
                Enumerable
                  .Range(0, m.VerticesCount / 4)
                  .Select(f => Face(m, f, c.Key))
              )
          )
          .Order(),
      ];

    // The whole body the principal gives, as it stands now.
    private MeshData Whole() {
      if (Twin.GetBehavior<BEBehaviorMotion>() is { } motion)
        return (MeshData)
          ReflectionHelpers.GetProperty(
            ReflectionHelpers.GetField(motion, "_still")!,
            "Body"
          )!;
      var hearth = (BlockEntityBlastFurnaceCold)Twin;
      var capi = (ICoreClientAPI)hearth.Api;
      Construction(hearth).PaidTextureSource(capi.Tesselator, out string paid);
      return ExMeshCache.GetOrCreate(
        capi,
        hearth.Block,
        hearth.MeshKey + "|" + paid,
        () => throw new InvalidOperationException("The hearth drew no body.")
      )!;
    }

    internal List<string> Body() {
      MeshData body = Whole();
      return
      [
        .. Enumerable
          .Range(0, body.VerticesCount / 4)
          .Select(f => Face(body, f, _at))
          .Order(),
      ];
    }

    internal void AssertBodyOnce() {
      List<string> body = Body();
      List<string> handed = Handed();
      Assert.NotEmpty(body);
      Assert.Equal(body.Count, handed.Count);
      Assert.Equal(body, handed);
    }

    // Half a voxel: parts laid flush against a cell overlap it or miss it by less.
    private const float Reach = 1 / 32f;

    // A face is handed by a cell its box meets, unless it meets no cell of the footprint.
    internal void AssertTouching() {
      var away = new List<string>();
      foreach ((BlockPos cell, List<MeshData> meshes) in _chunks)
        foreach (MeshData mesh in meshes.Where(Solid))
          for (int face = 0; face < mesh.VerticesCount / 4; face++) {
            float[] low = [9e9f, 9e9f, 9e9f];
            float[] high = [-9e9f, -9e9f, -9e9f];
            for (int v = face * 4; v < face * 4 + 4; v++)
              for (int axis = 0; axis < 3; axis++) {
                int[] at = [cell.X, cell.Y, cell.Z];
                float value = mesh.xyz[v * 3 + axis] + at[axis];
                low[axis] = Math.Min(low[axis], value);
                high[axis] = Math.Max(high[axis], value);
              }
            bool Meets(BlockPos c) {
              int[] at = [c.X, c.Y, c.Z];
              return Enumerable
                .Range(0, 3)
                .All(a =>
                  low[a] <= at[a] + 1 + Reach && high[a] >= at[a] - Reach
                );
            }
            if (!Meets(cell) && Cells.Any(Meets))
              away.Add(
                $"{cell}: {low[0] - cell.X},{low[1] - cell.Y},{low[2] - cell.Z} to {high[0] - cell.X},{high[1] - cell.Y},{high[2] - cell.Z}"
              );
          }
      Assert.True(away.Count == 0, string.Join("\n", away.Take(20)));
    }
  }
}
