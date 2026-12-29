using System;
using System.Collections.Generic;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="DeadKeys.OfDeclared"/>.</summary>
public class DeadKeysTests {
  private sealed class Planted : BlockEntity {
    private int _kept;

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetInt("kept", _kept);
      tree.SetInt("dead", 0);
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor world
    ) {
      base.FromTreeAttributes(tree, world);
      _kept = tree.GetInt("kept");
      if (tree.HasAttribute("alias"))
        _kept = tree.GetInt("alias");
    }
  }

  private sealed class Renamed : BlockEntity {
    private int _kept;

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      var sub = new TreeAttribute();
      sub.SetInt("kept", _kept);
      tree["sub"] = sub;
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor world
    ) {
      base.FromTreeAttributes(tree, world);
      if (tree.GetTreeAttribute("sub") is not { } sub)
        return;
      _kept = sub.HasAttribute("kept") ? sub.GetInt("kept") : sub.GetInt("old");
    }
  }

  // Writes "late", "name" and "rows/0" only once loaded from a tree that holds them.
  private sealed class Guarded : BlockEntity {
    private bool _set;
    private string? _name;
    private int _count;
    private readonly List<string> _rows = [];

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetBool("set", _set);
      tree.SetInt("count", _count);
      if (_count > 0)
        tree.SetInt("counted", 1);
      if (_set) {
        tree.SetInt("late", 1);
        tree.SetInt("size", 2);
      }
      if (_name != null)
        tree.SetString("name", _name);
      var rows = new TreeAttribute();
      foreach (string row in _rows)
        rows.SetInt(row, 0);
      tree["rows"] = rows;
      var list = new TreeAttribute();
      var item = new TreeAttribute();
      item.SetString("key", "a");
      list["0"] = item;
      tree["list"] = list;
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor world
    ) {
      base.FromTreeAttributes(tree, world);
      world.Logger.Warning("probed");
      _count = tree.GetInt("count");
      tree.GetInt("counted");
      _set = tree.GetBool("set") || tree.HasAttribute("name");
      if (_set)
        tree.GetInt("late");
      // Throws below a default of 2.
      _ = new int[tree.GetInt("size", 2) - 2];
      if (tree.HasAttribute("name"))
        _name = tree.GetString("name");
      _rows.Clear();
      _rows.Add("first");
      // Throws on a row read before it has its key.
      for (
        int i = 0;
        tree.GetTreeAttribute("list")?.GetTreeAttribute($"{i}") is { } row;
        i++
      )
        _rows.Add(row.GetString("key")!.Trim());
      foreach (var row in tree.GetTreeAttribute("rows"))
        _rows.Add(row.Key);
    }
  }

  private static DeadKeys.Report Of(Type type) {
    using var world = new TestWorld();
    return DeadKeys.OfDeclared(type, world);
  }

  [Fact]
  [PlantedDefect(typeof(DeadKeys), nameof(DeadKeys.OfDeclared))]
  public void A_dead_write_and_an_alias_are_reported() {
    DeadKeys.Report report = Of(typeof(Planted));

    Assert.Equal(["dead"], report.Unread);
    Assert.Equal(["alias"], report.Unwritten);
  }

  // Mutation: the loads without one key dropped.
  [Fact]
  public void An_alias_read_only_when_the_current_key_is_absent_is_reported() {
    DeadKeys.Report report = Of(typeof(Renamed));

    Assert.Empty(report.Unread);
    Assert.Equal(["sub/old"], report.Unwritten);
  }

  [Fact]
  public void Guarded_reads_numbered_rows_and_an_enumerated_tree_report_nothing() {
    DeadKeys.Report report = Of(typeof(Guarded));

    Assert.Empty(report.Unread);
    Assert.Empty(report.Unwritten);
  }
}
