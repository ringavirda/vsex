using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using ExpandedLib.Shapes.Ops.Boxes;
using ExpandedLib.Shapes.Serve;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>The box editor's mesh for parts that replace each other, over the tree's own sheets and layouts.</summary>
public class BoxMeshFormTests {
  private static readonly Lazy<MeshSource> Source = new(() =>
    new MeshSource(FixturePath.TreeRoot)
  );

  private static Sheet SheetOf(string code) =>
    Sheet.Read(
      FixturePath.Tree(
        Path.Combine(
          "mods",
          "iiex",
          "tests",
          "Data",
          "boxsheets",
          code + ".json"
        )
      )
    );

  private static IReadOnlyList<ControlInfo> ControlsOf(string code) =>
    LayoutDoc
      .Read(
        JObject.Parse(
          File.ReadAllText(
            FixturePath.Tree(
              Path.Combine(
                "mods/iiex/assets/iiex/layouts/furnace",
                code + ".json"
              )
            )
          )
        ),
        SheetOf(code)
      )
      .Controls;

  private static Dictionary<string, ControlState> Shown(params string[] ids) =>
    ids.ToDictionary(id => id, _ => ControlState.Shown);

  private static HashSet<string> Roots(JObject mesh) =>
    [.. mesh["quads"]!.Select(q => ((string)q["path"]!).Split('/')[0])];

  private static JObject Mesh(
    string code,
    int stage,
    Dictionary<string, ControlState>? states,
    IReadOnlyList<ControlInfo> controls
  ) => Source.Value.Mesh(SheetOf(code), stage, states, controls);

  // Fails when the chosen form's elements are not added, or when the forms it replaces are not left out.
  [Theory]
  [InlineData("y7bare", "y8bare")]
  [InlineData("y7hooped", "y8bare")]
  [InlineData("y7hooped", "y8hooped")]
  [InlineData("y7banded", "y8banded")]
  public void The_cupola_top_draws_the_chosen_form_of_each_course(
    string lower,
    string upper
  ) {
    IReadOnlyList<ControlInfo> controls = ControlsOf("cupolatop");
    string[] forms =
    [
      .. controls
        .Where(c =>
          ControlForm.For(c, controls) != null && !c.Id.StartsWith("y9")
        )
        .SelectMany(c => c.Elements!)
        .Distinct(),
    ];
    HashSet<string> drawn = Roots(
      Mesh(
        "cupolatop",
        SheetOf("cupolatop").FinishedStage,
        Shown(lower, upper),
        controls
      )
    );
    Assert.Equal(
      controls
        .Where(c => c.Id == lower || c.Id == upper)
        .SelectMany(c => c.Elements!)
        .Distinct()
        .Order(),
      forms.Where(drawn.Contains).Order()
    );
    Assert.Contains("Stage7", drawn);
  }

  // Fails when a form other than the plain one stands with nothing chosen, or when a form is added at a stage that has
  // not built its course.
  [Fact]
  public void Nothing_chosen_draws_the_stage_and_a_form_waits_for_its_course() {
    IReadOnlyList<ControlInfo> controls = ControlsOf("cupolatop");
    int finished = SheetOf("cupolatop").FinishedStage;
    Assert.Equal(
      Mesh("cupolatop", finished, null, []).ToString(),
      Mesh("cupolatop", finished, null, controls).ToString()
    );
    Assert.Equal(
      Mesh("cupolatop", 1, null, []).ToString(),
      Mesh("cupolatop", 1, Shown("y7banded", "y8banded"), controls).ToString()
    );
  }

  // Fails when an element two forms name is left out with the form not chosen.
  [Fact]
  public void An_element_two_forms_name_is_drawn_when_either_is_chosen() {
    List<ControlInfo> controls = [.. ControlsOf("cupolatop")];
    int bare = controls.FindIndex(c => c.Id == "y7bare");
    string shared = controls[bare].Elements![0];
    int hooped = controls.FindIndex(c => c.Id == "y7hooped");
    controls[hooped] = controls[hooped] with {
      Elements = [.. controls[hooped].Elements!, shared],
    };
    int finished = SheetOf("cupolatop").FinishedStage;
    foreach (string form in new[] { "y7bare", "y7hooped" })
      Assert.Contains(
        shared,
        Roots(Mesh("cupolatop", finished, Shown(form), controls))
      );
  }

  // Fails when every part control is taken as a form: the chimney set Hidden then loses its drawing.
  [Theory]
  [InlineData(ControlState.Shown)]
  [InlineData(ControlState.Hidden)]
  public void A_part_that_replaces_nothing_keeps_its_drawing(ControlState state) {
    IReadOnlyList<ControlInfo> controls = ControlsOf("coldblasttop");
    Assert.All(controls, c => Assert.Null(ControlForm.For(c, controls)));
    int finished = SheetOf("coldblasttop").FinishedStage;
    JObject set = Mesh(
      "coldblasttop",
      finished,
      new Dictionary<string, ControlState> { ["chimney"] = state },
      controls
    );
    Assert.Equal(
      Mesh("coldblasttop", finished, null, []).ToString(),
      set.ToString()
    );
    Assert.Contains(
      controls.Single(c => c.Id == "chimney").Elements![0],
      Roots(set)
    );
  }

  // Fails when the machine does not say which controls are forms: the panel then gives each its own Shown and Hidden.
  [Fact]
  public async Task The_machine_names_the_forms_of_each_course_and_the_boxes_follow_them() {
    using BoxServer app = BoxServer.Start(
      new BoxProject(FixturePath.TreeRoot),
      0,
      null,
      Source.Value
    );
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    JToken machine = JToken.Parse(
      await c.GetStringAsync("/api/machine/cupolatop")
    );
    Assert.Equal(
      [
        "y7bare:y7:plain",
        "y7hooped:y7:hooped",
        "y7banded:y7:banded",
        "y8bare:y8:plain",
        "y8hooped:y8:hooped",
        "y8banded:y8:banded",
        "y9bare:y9:plain",
        "y9hooped:y9:hooped",
        "y9raised:y9:raised",
        "y9raisedhooped:y9:raisedhooped",
        "y9old:y9:old",
      ],
      machine["controls"]!
        .Where(v => v["form"] is JObject)
        .Select(v => $"{v["id"]}:{v["form"]!["of"]}:{v["form"]!["name"]}")
    );
    JToken composed = JToken.Parse(
      await c.GetStringAsync(
        "/api/compose/cupolatop?states=y7bare:Hidden,y7hooped:Hidden,y7banded:Shown,y8bare:Hidden,y8hooped:Hidden,y8banded:Shown,y9bare:Shown,y9hooped:Hidden,y9raised:Hidden,y9raisedhooped:Hidden,y9old:Hidden"
      )
    );
    Assert.Equal(
      ["y7banded", "y8banded", "y9bare"],
      composed["cells"]!
        .SelectMany(v => v["selection"]!)
        .Select(v => (string?)v["id"])
        .Where(id => id != null && id.StartsWith('y'))
        .Distinct()
        .Order()
    );
  }
}
