using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Stock art measured against the simulation: the base shape an item is drawn at, and
/// the per-stage elements a route names, both checked against <see cref="StockForm"/>.</summary>
public class RolledStockStagesTests {
  private static string ShapeDir =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes");

  private static string RouteDir =>
    Path.Combine(RepoPaths.Assets("iiex"), "config", "processroutes");

  private static string ShapePath(StockForm form) =>
    Path.Combine(ShapeDir, form.Shape!.Replace("iiex:", "") + ".json");

  public static TheoryData<string> Forms() {
    var data = new TheoryData<string>();
    foreach (string name in StockFormRegistry.Shared.All.Keys)
      data.Add(name);
    return data;
  }

  private static StockForm Form(string name) =>
    StockFormRegistry.Shared.All[name];

  #region The base shape an item is drawn at

  [Theory]
  [MemberData(nameof(Forms))]
  public void Every_form_ships_the_base_element_its_item_points_at(string name) {
    // StockItemDefinitions renders this element; ItemStockPiece scales it for every undrawn gauge.
    StockForm form = Form(name);
    Assert.NotNull(form.Shape);
    Assert.NotNull(form.BaseElement);
    Assert.True(File.Exists(ShapePath(form)), $"missing {form.Shape}");

    // Throws naming the element if it is missing from the file.
    ShapeExtents.Of(ShapePath(form), form.BaseElement);
  }

  [Theory]
  [MemberData(nameof(Forms))]
  public void A_base_shape_is_drawn_at_the_section_its_form_declares(
    string name
  ) {
    StockForm form = Form(name);
    (float width, float thickness, float length) = ShapeExtents.Of(
      ShapePath(form),
      form.BaseElement
    );

    // Absolute, against the declaration, not against another stage.
    Assert.Equal(form.BaseWidth, width, 1);
    Assert.Equal(form.BaseThickness, thickness, 2);
    Assert.Equal(form.BaseLength, length, 1);
  }

  #endregion

  #region The stages a route draws

  /// <summary>Every (form, stage, element, flat family) a shipped route draws.</summary>
  public static TheoryData<string, float, string, string> DrawnStages() {
    var data = new TheoryData<string, float, string, string>();
    foreach (ProcessRoute route in Routes()) {
      if (
        route.Shape == null
        || !StockFormRegistry.Shared.All.ContainsKey(route.Family)
      )
        continue;

      foreach (ProcessStage stage in route.Stages) {
        // Flat families only: grooved art is drawn square and does not fit the spread model.
        string? flat = stage.AcceptedBy.FirstOrDefault(f =>
          f.StartsWith("flat", System.StringComparison.OrdinalIgnoreCase)
        );
        if (stage.Element == null || flat == null)
          continue;
        data.Add(route.Family, stage.Thickness, stage.Element, flat);
      }
    }
    return data;
  }

  [Theory]
  [MemberData(nameof(DrawnStages))]
  public void A_drawn_stage_is_the_width_the_spread_model_gives_it(
    string formName,
    float thickness,
    string element,
    string family
  ) {
    // Within 10%: the art is authored to settled sections, the model only approximates them.
    StockForm form = Form(formName);
    float model = form.WidthAt(thickness, family);
    float drawn = Measure(form, element).Width;

    Assert.True(
      System.MathF.Abs(drawn - model) <= model * 0.1f,
      $"{formName} {element}: drawn {drawn} wide against the model's {model}"
    );
  }

  [Theory]
  [MemberData(nameof(DrawnStages))]
  public void A_drawn_stage_is_as_thick_as_the_gauge_it_stands_for(
    string formName,
    float thickness,
    string element,
    string _
  ) => Assert.Equal(thickness, Measure(Form(formName), element).Thickness, 2);

  [Theory]
  [MemberData(nameof(DrawnStages))]
  public void A_drawn_stage_conserves_the_metal_it_started_with(
    string formName,
    float _,
    string element,
    string __
  ) {
    // Checks volume, not length: the width ceiling makes length alone unreliable.
    StockForm form = Form(formName);
    (float width, float t, float length) = Measure(form, element);

    float declared = form.BaseWidth * form.BaseThickness * form.BaseLength;
    Assert.True(
      System.MathF.Abs(width * t * length - declared) <= declared * 0.1f,
      $"{formName} {element}: {width * t * length} vx3 against the form's {declared}"
    );
  }

  #endregion

  #region The barrel every form has to fit

  [Fact]
  public void No_form_is_ever_wider_than_the_wide_barrel_can_swallow() {
    // The wide set's barrel must clear every form's width ceiling.
    const float wideBarrel = 24f; // RollSetItemDefinitions: the flat-wide set's barrel
    foreach (StockForm stock in StockFormRegistry.Shared.All.Values)
      Assert.True(
        stock.MaxWidth <= wideBarrel,
        $"{stock.Name} can outgrow the wide barrel"
      );
  }

  [Fact]
  public void A_pile_across_the_barrel_never_fits_a_narrow_barrel_which_is_why_it_needs_wide_rolls() =>
    Assert.True(Stock.Pile4.WidthAt(1f, "flatwide") > 6f);

  #endregion

  private static System.Collections.Generic.IEnumerable<ProcessRoute> Routes() {
    foreach (string file in Directory.EnumerateFiles(RouteDir, "*.json"))
      if (
        ProcessRoute.TryParse(
          new JsonObject(JToken.Parse(File.ReadAllText(file))),
          out ProcessRoute? route,
          out _
        )
      )
        yield return route!;
  }

  private static (float Width, float Thickness, float Length) Measure(
    StockForm form,
    string element
  ) {
    string shape = Routes()
      .First(r => r.Family == form.Name && r.Shape != null)
      .Shape!;
    (float Width, float Thickness, float Length) drawn = ShapeExtents.Of(
      Path.Combine(ShapeDir, shape.Replace("iiex:", "") + ".json"),
      element
    );
    // The plate stages lie with their width along Z.
    return element.StartsWith("PlatePile", System.StringComparison.Ordinal)
      ? (drawn.Length, drawn.Thickness, drawn.Width)
      : drawn;
  }
}
