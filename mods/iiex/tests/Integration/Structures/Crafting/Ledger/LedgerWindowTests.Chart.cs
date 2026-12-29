using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.Gui;
using IronIndustryExpanded.BlockStructures.Crafting.Ledger;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

public partial class LedgerWindowTests {
  private const string Lathe = "iiex:forming-lathe-n";
  private const string Drill = "iiex:forming-drillingpress-n";
  private const string Shaper = "iiex:forming-shaper-n";
  private const string Hearth = "iiex:furnace-coldblasthearth-n";
  private const string Top = "iiex:furnace-coldblasttop-n";

  private static string[] OrderFor(string name) =>
    name switch {
      "lathe" => [Lathe],
      "blast" => [Hearth, Top],
      _ => [Lathe, Drill, Shaper],
    };

  private static LedgerChartPane ChartOf(Desk desk) =>
    (LedgerChartPane)desk.Open.Composer["chartpane"];

  private static void Toggle(Desk desk, string key) {
    ElementBounds bounds = desk.Open.Composer[key].Bounds;
    var args = new MouseEvent(
      (int)bounds.absX + 5,
      (int)bounds.absY + 5,
      EnumMouseButton.Left,
      0
    );
    desk.Open.Composer[key].OnMouseDownOnElement(desk.Open.Rig.Api, args);
  }

  /// <summary>A window showing the chart of the machines of <paramref name="name"/>, as a draft or an open
  /// order.</summary>
  private Desk Charted(
    string name,
    bool order = false,
    string locale = "en",
    float scale = 1f
  ) {
    Desk desk = Sit(locale: locale, scale: scale);
    foreach (string code in OrderFor(name)) {
      desk.Load(code);
      desk.Server.AddHead(desk.Ann, code, 1);
    }
    desk.Sync(World);
    if (order) {
      desk.Charcoal(2);
      Press(desk, "enter");
      Tab(desk.Open, GuiDialogLedger.OrdersTab);
    }
    Toggle(desk, "chart");
    return desk;
  }

  private static int NodeOf(
    LedgerChartPane pane,
    System.Func<LedgerRow, bool> row
  ) => pane.Chart!.Nodes.ToList().FindIndex(n => row(pane.Rows[n.Line]));

  private static (int X, int Y) Show(LedgerChartPane pane, int node) {
    pane.Across += (float)(
      pane.NodeAt(node).X - pane.Bounds.renderX - (pane.Bounds.InnerWidth / 2)
    );
    pane.ScrollOffset = (float)
      Math.Clamp(
        pane.ScrollOffset
          + pane.NodeAt(node).Y
          - pane.Bounds.renderY
          - (pane.Bounds.InnerHeight / 2),
        0,
        Math.Max(0, pane.TotalHeight - pane.Bounds.InnerHeight)
      );
    (double x, double y) = pane.NodeAt(node);
    return ((int)x + 20, (int)y + 20);
  }

  private static void PointAt(Desk desk, int node) {
    (int x, int y) = Show(ChartOf(desk), node);
    desk.Open.Rig.Api.Input.MouseX.Returns(x);
    desk.Open.Rig.Api.Input.MouseY.Returns(y);
  }

  private void ClickNode(Desk desk, int node, EnumMouseButton button) {
    LedgerChartPane pane = ChartOf(desk);
    (int x, int y) = Show(pane, node);
    pane.OnMouseDown(desk.Open.Rig.Api, new MouseEvent(x, y, button, 0));
    pane.OnMouseUp(desk.Open.Rig.Api, new MouseEvent(x, y, button, 0));
    desk.Sync(World);
  }

  private static int Crossings(LedgerChart chart, System.Func<int, double> row) {
    int crossed = 0;
    for (int a = 0; a < chart.Links.Count; a++)
      for (int b = a + 1; b < chart.Links.Count; b++) {
        LedgerLink one = chart.Links[a];
        LedgerLink two = chart.Links[b];
        if (
          chart.Nodes[one.From].Column == chart.Nodes[two.From].Column
          && chart.Nodes[one.To].Column == chart.Nodes[two.To].Column
          && (row(one.From) - row(two.From)) * (row(one.To) - row(two.To)) < 0
        )
          crossed++;
      }
    return crossed;
  }

  #region The chart

  // Fails when a thing is not one column left of the nearest that needs it, shares a place, or is a kept tool or a
  // byproduct, another line is missing, or the links cross as much as unsorted.
  [Theory]
  [InlineData("lathe")]
  [InlineData("blast")]
  [InlineData("three")]
  public void A_chart_stands_each_thing_left_of_what_needs_it(string name) {
    using Desk desk = Charted(name);
    LedgerBill bill = desk.Open.Bills.Get(desk.Draft!.Heads, [], () => { })!;
    LedgerChart chart = ChartOf(desk).Chart!;

    Assert.True(chart.Links.Count > 20, $"{chart.Links.Count} links");
    for (int i = 0; i < chart.Nodes.Count; i++) {
      int[] needs =
      [
        .. chart
          .Links.Where(l => l.From == i)
          .Select(l => chart.Nodes[l.To].Column),
      ];
      Assert.Equal(
        needs.Length == 0 ? chart.Columns - 1 : needs.Min() - 1,
        chart.Nodes[i].Column
      );
    }
    Assert.Equal(
      chart.Nodes.Count,
      chart.Nodes.Select(n => (n.Column, n.Row)).Distinct().Count()
    );
    Assert.All(chart.Nodes, n => Assert.InRange(n.Row, 0, chart.Rows - 1));
    Assert.Equal(
      Enumerable
        .Range(0, bill.Lines.Count)
        .Where(i =>
          bill.Lines[i].Line
            is { Kind: not (BillLineKind.Kept or BillLineKind.Byproduct) }
        ),
      chart.Nodes.Select(n => n.Line)
    );
    int sorted = Crossings(chart, n => chart.Nodes[n].Row);
    int plain = Crossings(chart, n => n);
    Assert.True(sorted < plain, $"{sorted} crossings, {plain} unsorted");
  }

  private static BillLine Thing(
    BillDepartment department,
    string code,
    params BillLine[] parents
  ) =>
    new(
      department,
      department == BillDepartment.Stores
        ? BillLineKind.Store
        : BillLineKind.Work,
      code,
      1,
      "",
      Pieces: 1,
      For: parents.Length == 0
        ? null
        : [.. parents.Select(p => new BillFor(p.Department, p.Kind, p.Code, 1))]
    );

  // Fails when pointing at a thing lights only one step of its links, only one way, or what its raw goods also go into.
  [Fact]
  public void A_thing_lights_its_links_to_the_raw_goods_and_to_the_product() {
    BillLine product = Thing(BillDepartment.Bench, "product");
    BillLine part = Thing(BillDepartment.Smithy, "part", product);
    BillLine other = Thing(BillDepartment.Smithy, "other", product);
    BillLine blank = Thing(BillDepartment.Smithy, "blank", part);
    BillLine iron = Thing(BillDepartment.Stores, "iron", blank, other);
    BillLine brick = Thing(BillDepartment.Stores, "brick", product);
    BillLine?[] lines = [null, product, part, other, blank, iron, brick];
    LedgerChart chart = LedgerChart.Of(lines);
    string Code(int node) => lines[chart.Nodes[node].Line]!.Code;

    (bool[] nodes, bool[] links) = chart.Lit(1);

    Assert.Equal("part", Code(1));
    Assert.Equal(
      ["product", "part", "blank", "iron"],
      Enumerable.Range(0, nodes.Length).Where(n => nodes[n]).Select(Code)
    );
    Assert.Equal(
      ["part-product", "blank-part", "iron-blank"],
      chart
        .Links.Where((_, i) => links[i])
        .Select(l => $"{Code(l.From)}-{Code(l.To)}")
    );
  }

  // Fails when a link of the chart ends away from its two things or has a gap in it.
  [Fact]
  public void A_links_strokes_join_its_two_things() {
    using Desk desk = Charted("three");
    LedgerChart chart = ChartOf(desk).Chart!;

    IReadOnlyList<IReadOnlyList<LedgerStroke>> strokes = chart.Strokes(120, 44);

    for (int i = 0; i < chart.Links.Count; i++) {
      LedgerNode from = chart.Nodes[chart.Links[i].From];
      LedgerNode to = chart.Nodes[chart.Links[i].To];
      Assert.Equal(
        (from.Column * 120) + LedgerChart.NodeSize,
        strokes[i][0].X,
        0.01
      );
      Assert.Equal(
        to.Column * 120,
        strokes[i][^1].X + strokes[i][^1].Width,
        0.01
      );
      Assert.InRange(
        strokes[i][0].Y - (from.Row * 44),
        0,
        LedgerChart.NodeSize
      );
      Assert.InRange(strokes[i][^1].Y - (to.Row * 44), 0, LedgerChart.NodeSize);
      for (int s = 1; s < strokes[i].Count; s++)
        Assert.True(Touch(strokes[i][s - 1], strokes[i][s]));
    }

    static bool Touch(LedgerStroke a, LedgerStroke b) =>
      a.X <= b.X + b.Width + 0.01
      && b.X <= a.X + a.Width + 0.01
      && a.Y <= b.Y + b.Height + 0.01
      && b.Y <= a.Y + a.Height + 0.01;
  }

  // Fails when the thing under the mouse hovers nothing, or keeps the hover with the mouse off the chart's
  // things (mutation: the chart's Offer dropped).
  [Fact]
  public void A_thing_on_the_chart_hovers_its_stack() {
    using Desk desk = Charted("lathe");
    LedgerChartPane pane = ChartOf(desk);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(
      desk.Open.Rig,
      desk.Open.Dialog
    );
    int node = NodeOf(pane, r => r.Stacks.Count > 0);
    (int x, int y) = Show(pane, node);

    mouse.Move(x, y);
    Assert.Equal(node, pane.Pointed);
    Assert.Equal(
      pane.Rows[pane.Chart!.Nodes[node].Line].Stacks[0].Collectible.Code,
      mouse.Hovered!.Collectible.Code
    );

    mouse.Move(pane.Bounds.absX + 5, pane.Bounds.absY - 5);
    Assert.Null(mouse.Hovered);
  }

  // Fails when a left click on a thing of an open order does not tick its line and only its line, or a second one
  // does not take the tick back.
  [Fact]
  public void A_click_on_a_thing_ticks_its_line() {
    using Desk desk = Charted("lathe", order: true);
    LedgerBill bill = desk.Open.Bills.Get(OrderOf(desk).Heads, [], () => { })!;
    LedgerChartPane pane = ChartOf(desk);
    int node = pane.Chart!.Nodes.Count / 2;
    int line = pane.Chart.Nodes[node].Line;
    Assert.False(pane.Rows[line].Ticked);

    ClickNode(desk, node, EnumMouseButton.Left);

    Assert.Equal(bill.Keys[line], Assert.Single(OrderOf(desk).Ticks).Key);
    Assert.True(pane.Rows[line].Ticked);
    Assert.Contains("Annabel Smithson", pane.Rows[line].Tooltip);

    ClickNode(desk, node, EnumMouseButton.Left);

    Assert.Empty(OrderOf(desk).Ticks);
  }

  // Fails when a right click on a thing with several sources does not take the next for the draft or the order, its
  // tooltip does not name that source, the chart stays as it was, or a thing with one source answers.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_right_click_on_a_thing_switches_its_source(bool order) {
    using Desk desk = Charted("lathe", order);
    LedgerBill bill = desk.Open.Bills.Get(
      order ? OrderOf(desk).Heads : desk.Draft!.Heads,
      [],
      () => { }
    )!;
    LedgerChartPane pane = ChartOf(desk);
    LedgerChart before = pane.Chart!;
    desk.Sent.Clear();

    ClickNode(desk, NodeOf(pane, r => r.Zones == null), EnumMouseButton.Right);
    Assert.Empty(desk.Sent);

    int node = NodeOf(pane, r => r.Zones != null);
    int line = before.Nodes[node].Line;
    BillOption next = bill.Options[line][
      (bill.Options[line].ToList().FindIndex(o => o.Current) + 1)
        % bill.Options[line].Count
    ];
    Assert.Contains(next.Text, pane.Rows[line].Tooltip);
    ClickNode(desk, node, EnumMouseButton.Right);

    LedgerRequest sent = Assert.Single(desk.Sent);
    Assert.Equal((LedgerVerb.Choose, order ? 1 : 0), (sent.Verb, sent.Number));
    Assert.Equal(
      NextChoices(bill.Options[line]).Select(c => (c.Of, c.Take)),
      (order ? OrderOf(desk).Choices : desk.Draft!.Choices).Select(c =>
        (c.Of, c.Take)
      )
    );
    Assert.NotSame(before, pane.Chart);
  }

  // Fails when a click on a part of the draft's chart does not add it to the order as its line does.
  [Fact]
  public void A_click_on_a_part_of_the_drafts_chart_orders_it() {
    using Desk desk = Charted("lathe");
    LedgerBill bill = desk.Open.Bills.Get(desk.Draft!.Heads, [], () => { })!;
    LedgerChartPane pane = ChartOf(desk);
    int node = NodeOf(pane, r => r.Live);
    int line = pane.Chart!.Nodes[node].Line;

    ClickNode(desk, node, EnumMouseButton.Left);

    Assert.Equal(
      new LedgerHead(bill.Lines[line].Line!.Code, bill.Adds[line]),
      desk.Draft!.Heads[^1]
    );
  }

  // Fails when a frame of a chart at rest makes a text or a texture, pointed at or not, or a tick lays the chart out
  // again.
  [Fact]
  public void A_frame_of_the_chart_builds_nothing() {
    using Desk desk = Charted("lathe", order: true);
    LedgerChart chart = ChartOf(desk).Chart!;
    Assert.Equal(0, MadeBySecondFrame());

    PointAt(desk, 5);
    Assert.Equal(0, MadeBySecondFrame());
    Assert.Equal(5, ChartOf(desk).Pointed);

    ClickNode(desk, 5, EnumMouseButton.Left);
    Assert.Same(chart, ChartOf(desk).Chart);

    int MadeBySecondFrame() {
      IGuiAPI gui = desk.Open.Rig.Api.Gui;
      desk.Open.Rig.Render(desk.Open.Composer).Dispose();
      gui.ClearReceivedCalls();
      ChartOf(desk).RenderInteractiveElements(0.02f);
      return gui.ReceivedCalls().Count();
    }
  }

  // Fails when dragging the ground, the bar across, the wheel with Shift or the wheel alone leaves the chart where it
  // was, or any of them turns it past its edge.
  [Fact]
  public void A_chart_larger_than_the_pane_scrolls_both_ways() {
    using Desk desk = Charted("three", scale: 2.5f);
    LedgerChartPane pane = ChartOf(desk);
    ICoreClientAPI api = desk.Open.Rig.Api;
    Assert.True(pane.TotalWidth > pane.Bounds.InnerWidth);
    Assert.True(pane.TotalHeight > pane.Bounds.InnerHeight);
    float across = pane.Across;
    float down = pane.ScrollOffset;
    Assert.Equal(pane.TotalWidth - pane.Bounds.InnerWidth, across, 1.0);

    int left = (int)pane.Bounds.absX;
    int top = (int)pane.Bounds.absY;
    (int x, int y) = Enumerable
      .Range(0, 400)
      .Select(i => (left + 40 + i, top + 4))
      .First(p =>
        Enumerable
          .Range(0, pane.Chart!.Nodes.Count)
          .All(n =>
            Math.Abs(pane.NodeAt(n).X + 28 - p.Item1) > 40
            || Math.Abs(pane.NodeAt(n).Y + 28 - p.Item2) > 40
          )
      );
    Drag(x, y, x + 30, y - 10);
    Assert.Equal(across - 30, pane.Across, 1.0);
    Assert.Equal(down + 10, pane.ScrollOffset, 1.0);
    Assert.Equal(pane.ScrollOffset, pane.Scrollbar!.CurrentYPosition, 1.0);
    Drag(x, y, x + 100000, y + 100000);
    Assert.Equal((0f, 0f), (pane.Across, pane.ScrollOffset));

    int bar = (int)(top + pane.Bounds.InnerHeight - 4);
    Drag(left + 5, bar, left + 100000, bar);
    Assert.Equal(pane.TotalWidth - pane.Bounds.InnerWidth, pane.Across, 1.0);

    api.Input.MouseX.Returns(x);
    api.Input.MouseY.Returns(y);
    Wheel();
    Assert.True(pane.ScrollOffset > 0);
    float shown = pane.ScrollOffset;
    api.Input.KeyboardKeyState[(int)GlKeys.ShiftLeft] = true;
    pane.Across = 0;
    Wheel();
    Assert.True(pane.Across > 0);
    Assert.Equal(shown, pane.ScrollOffset);

    void Drag(int x1, int y1, int x2, int y2) {
      pane.OnMouseDown(api, new MouseEvent(x1, y1, EnumMouseButton.Left, 0));
      pane.OnMouseMove(api, new MouseEvent(x2, y2, EnumMouseButton.Left, 0));
      pane.OnMouseUp(api, new MouseEvent(x2, y2, EnumMouseButton.Left, 0));
      pane.OnMouseMove(api, new MouseEvent(0, 0, EnumMouseButton.Left, 0));
    }

    void Wheel() =>
      pane.OnMouseWheel(api, new MouseWheelEventArgs { deltaPrecise = -1 });
  }

  // Fails when the choice of chart or list is lost by a change of tab or by closing, or List does not bring the rows
  // back.
  [Fact]
  public void The_chart_stays_over_a_tab_change_and_on_reopening() {
    using Desk desk = Charted("lathe", order: true);
    Tab(desk.Open, GuiDialogLedger.BillTab);
    Assert.True(desk.Open.Dialog.Chart);
    Assert.Equal(0, ChartOf(desk).Chart!.Columns);
    Assert.Equal(Say("ledger-chart-empty"), ChartOf(desk).EmptyText);
    Tab(desk.Open, GuiDialogLedger.OrdersTab);

    desk.Open.Dialog.OnGuiClosed();
    desk.Open.Dispose();
    Reopen(desk);
    Assert.True(desk.Open.Dialog.Chart);
    Assert.True(ChartOf(desk).Chart!.Columns > 1);

    Toggle(desk, "list");
    Assert.False(desk.Open.Dialog.Chart);
    Assert.True(Rows(desk, "order").Count > 10);
  }

  // Fails when a completed order's chart can be ticked or switched.
  [Fact]
  public void A_completed_orders_chart_only_shows() {
    using Desk desk = Charted("lathe", order: true);
    Press(desk, "complete");
    Assert.True(desk.Open.Dialog.History);
    LedgerChartPane pane = ChartOf(desk);
    Assert.True(pane.Chart!.Columns > 1);
    desk.Sent.Clear();

    for (int i = 0; i < pane.Chart.Nodes.Count; i++) {
      ClickNode(desk, i, EnumMouseButton.Left);
      ClickNode(desk, i, EnumMouseButton.Right);
    }

    Assert.Empty(desk.Sent);
  }

  // Fails when a window with a chart lays a text past its box or onto a sibling, or grows past the screen.
  [Theory]
  [InlineData("lathe", "en", 1f)]
  [InlineData("lathe", "ru", 1f)]
  [InlineData("lathe", "uk", 1f)]
  [InlineData("blast", "en", 1f)]
  [InlineData("blast", "ru", 1f)]
  [InlineData("blast", "uk", 1f)]
  [InlineData("three", "en", 1f)]
  [InlineData("three", "ru", 1f)]
  [InlineData("three", "uk", 1f)]
  [InlineData("three", "en", 1.5f)]
  public void A_chart_lays_out_without_findings(
    string name,
    string locale,
    float scale
  ) {
    using Desk desk = Charted(name, name != "blast", locale, scale);
    LedgerChartPane pane = ChartOf(desk);
    LedgerChart chart = pane.Chart!;
    if (name != "three") {
      for (int i = 0; i < 4 && name == "lathe"; i++)
        ClickNode(desk, chart.Nodes.Count - 1 - (3 * i), EnumMouseButton.Left);
      PointAt(
        desk,
        Enumerable
          .Range(0, chart.Nodes.Count)
          .Where(n => chart.Nodes[n].Column < chart.Columns - 2)
          .MaxBy(n => chart.Links.Count(l => l.From == n))
      );
    }

    Assert.Empty(WindowLayout.Check(desk.Open.Composer));
    Assert.True(desk.Open.Composer.Bounds.OuterWidth <= 1920);
    Assert.True(desk.Open.Composer.Bounds.OuterHeight <= 1080);

    using WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40);
    string file =
      scale == 1f
        ? $"chart-{name}-{locale}"
        : $"chart-{name}-{locale}-{scale:0.0}";
    Save(frame, file);
    File.WriteAllText(
      Path.Combine(OutDir, file + ".txt"),
      $"{chart.Nodes.Count} nodes, {chart.Links.Count} links, {chart.Columns} columns, most {chart.Rows}: "
        + string.Join(
          " ",
          Enumerable
            .Range(0, chart.Columns)
            .Select(c => chart.Nodes.Count(n => n.Column == c))
        )
        + $"; crossings {Crossings(chart, n => chart.Nodes[n].Row)} of {Crossings(chart, n => n)}"
        + $"; pane {pane.Bounds.InnerWidth:0} x {pane.Bounds.InnerHeight:0}, chart {pane.TotalWidth:0} x {pane.TotalHeight:0}\n"
    );
  }

  // Fails when the chart of a furnace drops the bloomery group's lines, or does not join the bloom to the ore and charcoal
  // it is made of.
  [Fact]
  public void A_chart_stands_the_bloomery_group_left_of_the_iron_it_makes() {
    using GameIronPlans plans = new(World);
    using Desk desk = Charted("blast");
    LedgerChartPane pane = ChartOf(desk);
    LedgerChart chart = pane.Chart!;
    int bloom = NodeOf(pane, r => r.Text.Contains("Iron bloom"));
    int ore = NodeOf(pane, r => r.Text.Contains("Any iron ore"));
    int charcoal = NodeOf(pane, r => r.Text.Contains("Charcoal"));
    Assert.All([bloom, ore, charcoal], n => Assert.True(n >= 0));
    Assert.True(chart.Nodes[ore].Column < chart.Nodes[bloom].Column);
    Assert.True(chart.Nodes[charcoal].Column < chart.Nodes[bloom].Column);
    Assert.Contains(chart.Links, l => l.From == ore && l.To == bloom);
    Assert.Contains(chart.Links, l => l.From == charcoal && l.To == bloom);
    PointAt(desk, bloom);

    Assert.Empty(WindowLayout.Check(desk.Open.Composer));
    using WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40);
    Save(frame, "chart-bloom-en");
  }

  #endregion
}
