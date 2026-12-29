using ExpandedLib.Assets;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class LayoutPatchTests {
  private static string Patch(string text, string updated) =>
    LayoutPatch.Apply(PositionedJson.Parse(text), JToken.Parse(updated));

  // Fails when a number equal to the one in the file is written again in the writer's form.
  [Fact]
  public void A_number_equal_to_the_files_keeps_its_form() {
    string text = "{\"a\": [1.0, 2e0, 3], \"b\": 4}";
    Assert.Equal(
      "{\"a\": [1.0, 2e0, 3], \"b\": 5}",
      Patch(text, "{\"a\": [1, 2, 3], \"b\": 5}")
    );
  }

  // Fails when a comment or the layout of the file around a changed value is lost.
  [Fact]
  public void Comments_and_layout_around_a_changed_value_stay() {
    string text = "{\n  // keep\n  \"a\": [1,   2],\n  \"b\": true\n}\n";
    Assert.Equal(
      "{\n  // keep\n  \"a\": [1,   3],\n  \"b\": true\n}\n",
      Patch(text, "{\"a\": [1, 3], \"b\": true}")
    );
  }

  // Fails when an array that grew is replaced whole instead of taking the new item after the last.
  [Fact]
  public void An_array_that_grew_takes_the_new_item_after_the_last() {
    Assert.Equal(
      "{\"a\": [{\"box\": [0, 0, 0, 1, 1, 1]}, {\"box\": [1, 1, 1, 2, 2, 2]}]}",
      Patch(
        "{\"a\": [{\"box\": [0, 0, 0, 1, 1, 1]}]}",
        "{\"a\": [{\"box\": [0, 0, 0, 1, 1, 1]}, {\"box\": [1, 1, 1, 2, 2, 2]}]}"
      )
    );
    Assert.Equal(
      "{\"a\": [\n    1,\n    2\n  ]}",
      Patch("{\"a\": [\n    1\n  ]}", "{\"a\": [1, 2]}")
    );
  }

  // Fails when an object that gained a key is replaced whole: the text around its other members is rewritten.
  [Fact]
  public void An_object_that_gained_a_key_takes_it_after_its_last_member() {
    Assert.Equal(
      "{\"at\": [0,   0, 0], \"pinned\": true}",
      Patch("{\"at\": [0,   0, 0]}", "{\"at\": [0, 0, 0], \"pinned\": true}")
    );
    Assert.Equal(
      "{\n  // keep\n  \"at\": [0,   0, 0],\n  \"pinned\": true\n}",
      Patch(
        "{\n  // keep\n  \"at\": [0,   0, 0]\n}",
        "{\"at\": [0, 0, 0], \"pinned\": true}"
      )
    );
  }

  // Fails when an object that lost a key keeps it, or an array that shrank keeps the dropped item.
  [Fact]
  public void An_object_that_lost_a_key_and_a_shorter_array_are_replaced_as_written() {
    Assert.Equal(
      "{\"at\": [0, 0, 0]}",
      Patch("{\"at\": [0, 0, 0], \"emptied\": true}", "{\"at\": [0, 0, 0]}")
    );
    Assert.Equal("{\"a\": [1]}", Patch("{\"a\": [1, 2]}", "{\"a\": [1]}"));
  }

  // Fails when a replaced value past 80 columns is written on one line.
  [Fact]
  public void A_replaced_value_that_does_not_fit_in_80_columns_is_written_over_lines() {
    string long1 = string.Join(", ", System.Linq.Enumerable.Range(100, 20));
    string text = "{\"a\": [1]}";
    string result = Patch(text, $"{{\"a\": [1], \"b\": [{long1}]}}");
    Assert.Contains("\"b\": [\n  100,\n", result);
  }

  // Fails when a replaced value loses the tab indent of its line.
  [Fact]
  public void A_replaced_value_keeps_the_tab_indent_of_its_line() {
    string items = string.Join(", ", System.Linq.Enumerable.Range(100, 21));
    string shorter = string.Join(", ", System.Linq.Enumerable.Range(100, 20));
    string result = Patch(
      $"{{\n\t\"b\": [{items}]\n}}",
      $"{{\"b\": [{shorter}]}}"
    );
    Assert.EndsWith("\n\t]\n}", result);
  }
}
