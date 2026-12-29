using System.Linq;
using ExpandedLib.FastForwarding;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The cells a group member saves: offsets from its own, read from the absolute triples of an older
/// save.</summary>
public class FastForwardSavedLinkTests {
  private static int[]? Offsets(ITreeAttribute tree, string key) =>
    (tree[key] as IntArrayAttribute)?.value;

  // Loads a saved tree into a member at another cell, in the order the game does.
  private static TickMember LoadAt(
    TestWorld w,
    BlockPos pos,
    ITreeAttribute saved
  ) {
    var tree = (TreeAttribute)saved.Clone();
    tree.SetInt("posx", pos.X);
    tree.SetInt("posy", pos.InternalY);
    tree.SetInt("posz", pos.Z);
    var member = new TickMember();
    w.Place(
      pos,
      TestBlocks.Configure(new Block(), "test:tickmember", 94),
      member
    );
    member.FromTreeAttributes(tree, w.World);
    w.Initialize(member);
    return member;
  }

  // Fails when the older triples are not read, or an offset is written from another cell than the member's.
  [Fact]
  public void An_older_record_names_the_same_cells_and_is_saved_as_offsets() {
    var w = new TestWorld();
    var at = new BlockPos(100, 60, -40, 1);
    int y = at.InternalY;
    var old = new TreeAttribute();
    old["ff_ports"] = new IntArrayAttribute([102, y + 1, -40]);
    old["ff_peers"] = new IntArrayAttribute([100, y, -37, 97, y - 2, -40]);
    var member = new TickMember();
    w.Place(
      at,
      TestBlocks.Configure(new Block(), "test:tickmember", 94),
      member
    );
    old.SetInt("posx", at.X);
    old.SetInt("posy", y);
    old.SetInt("posz", at.Z);

    member.FromTreeAttributes(old, w.World);
    var written = new TreeAttribute();
    member.ToTreeAttributes(written);

    Assert.Equal([2, 1, 0], Offsets(written, "ff_portsOff"));
    Assert.Equal([0, 0, 3, -3, -2, 0], Offsets(written, "ff_peersOff"));
    Assert.False(written.HasAttribute("ff_ports"));
    Assert.False(written.HasAttribute("ff_peers"));
  }

  // Fails when a saved record names the original's cells, or its offsets are counted from another cell than
  // the loading member's.
  [Fact]
  public void A_copy_beside_its_original_is_in_a_group_of_its_own() {
    var w = new TestWorld();
    var at = new BlockPos(5, 5, 0);
    var partner = new BlockPos(45, 5, 0);
    TickMember original = FastForwardMemberTests.Place(w, at, partner);
    FastForwardMemberTests.Place(w, partner);
    w.Tick();
    var saved = new TreeAttribute();
    original.ToTreeAttributes(saved);

    BlockPos copy = at.AddCopy(0, 0, 10);
    BlockPos copiedPartner = partner.AddCopy(0, 0, 10);
    FastForwardMemberTests.Place(w, copiedPartner);
    LoadAt(w, copy, saved);
    w.Tick();

    var groups = w
      .Networks.FastForward.Groups.Select(g =>
        g.Members.Select(m => m.Pos).OrderBy(p => p.X).ToArray()
      )
      .OrderBy(g => g[0].Z)
      .ToArray();
    Assert.Equal(2, groups.Length);
    Assert.Equal([at, partner], groups[0]);
    Assert.Equal([copy, copiedPartner], groups[1]);
  }

  // Fails when a paste of an older file joins its copy to the original's cells.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_pasted_member_drops_the_absolute_cells_of_an_older_file(
    bool machine
  ) {
    var w = new TestWorld();
    var copy = new BlockPos(5, 5, 10);
    BlockEntity pasted = machine ? new CoverMachine() : new TickMember();
    w.Place(
      copy,
      TestBlocks.Configure(new Block(), "test:tickmember", 94),
      pasted
    );
    w.Initialize(pasted);
    var old = new TreeAttribute();
    old["ff_peers"] = new IntArrayAttribute([45, 5, 0]);
    old.SetInt("posx", copy.X);
    old.SetInt("posy", copy.InternalY);
    old.SetInt("posz", copy.Z);

    pasted.FromTreeAttributes(old, w.World);
    pasted.OnPlacementBySchematic(
      (ICoreServerAPI)w.Api,
      w.Accessor,
      copy,
      null!,
      0,
      null!,
      false
    );
    var written = new TreeAttribute();
    pasted.ToTreeAttributes(written);

    Assert.Equal([], Offsets(written, "ff_peersOff"));
  }

  // Fails when the pasted member does not take the record read after it joined its group.
  [Fact]
  public void A_pasted_member_takes_the_record_of_its_tree() {
    var w = new TestWorld();
    var at = new BlockPos(5, 5, 0);
    var partner = new BlockPos(45, 5, 0);
    TickMember original = FastForwardMemberTests.Place(w, at, partner);
    FastForwardMemberTests.Place(w, partner);
    w.Tick();
    var saved = new TreeAttribute();
    original.ToTreeAttributes(saved);

    BlockPos copy = at.AddCopy(0, 0, 10);
    BlockPos copiedPartner = partner.AddCopy(0, 0, 10);
    FastForwardMemberTests.Place(w, copiedPartner);
    TickMember pasted = FastForwardMemberTests.Place(w, copy);
    saved.SetInt("posx", copy.X);
    saved.SetInt("posy", copy.InternalY);
    saved.SetInt("posz", copy.Z);
    pasted.FromTreeAttributes(saved, w.World);
    pasted.OnPlacementBySchematic(
      (ICoreServerAPI)w.Api,
      w.Accessor,
      copy,
      null!,
      0,
      null!,
      false
    );
    w.Tick();

    Assert.Equal(
      [copy, copiedPartner],
      w.Networks.FastForward.GroupOf(copy)!
        .Members.Select(m => m.Pos)
        .OrderBy(p => p.X)
    );
  }
}
