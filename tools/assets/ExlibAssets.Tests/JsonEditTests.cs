using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public class JsonEditTests {
  private static PositionedJson Doc(string text) => PositionedJson.Parse(text);

  private static string Add(string text, string? after = null) =>
    JsonEdit.InsertMember(Doc(text), "", "n", new JValue("N"), after).Text;

  private static string Drop(string text, string key) =>
    JsonEdit.RemoveMember(Doc(text), "/" + key).Text;

  // Fails when the new member's indent or line ends are fixed and not copied from the one before.
  [Theory]
  [InlineData(
    "{\n \"a\": 1,\n \"b\": 2\n}\n",
    "{\n \"a\": 1,\n \"n\": \"N\",\n \"b\": 2\n}\n"
  )]
  [InlineData(
    "{\n  \"a\": 1,\n  \"b\": 2\n}\n",
    "{\n  \"a\": 1,\n  \"n\": \"N\",\n  \"b\": 2\n}\n"
  )]
  [InlineData(
    "{\n\t\"a\": 1,\n\t\"b\": 2\n}\n",
    "{\n\t\"a\": 1,\n\t\"n\": \"N\",\n\t\"b\": 2\n}\n"
  )]
  [InlineData(
    "{\r\n  \"a\": 1,\r\n  \"b\": 2\r\n}",
    "{\r\n  \"a\": 1,\r\n  \"n\": \"N\",\r\n  \"b\": 2\r\n}"
  )]
  [InlineData("{\"a\": 1, \"b\": 2}", "{\"a\": 1, \"n\": \"N\", \"b\": 2}")]
  [InlineData(
    "{\n  \"a\": 1, // about a\n  \"b\": 2\n}",
    "{\n  \"a\": 1, // about a\n  \"n\": \"N\",\n  \"b\": 2\n}"
  )]
  public void A_member_after_another_takes_its_indent_and_form(
    string text,
    string expected
  ) => Assert.Equal(expected, Add(text, "a"));

  // Fails when the comma of the member before an appended one lands after its comment, or a
  // trailing comma is doubled or lost.
  [Theory]
  [InlineData(
    "{\n\t\"a\": 1 // about a\n}",
    "{\n\t\"a\": 1, // about a\n\t\"n\": \"N\"\n}"
  )]
  [InlineData("{\n  \"a\": 1,\n}", "{\n  \"a\": 1,\n  \"n\": \"N\",\n}")]
  [InlineData("{\"a\": 1}", "{\"a\": 1, \"n\": \"N\"}")]
  [InlineData("{}", "{\"n\": \"N\"}")]
  [InlineData("{\n}", "{\n  \"n\": \"N\"\n}")]
  public void An_appended_member(string text, string expected) =>
    Assert.Equal(expected, Add(text));

  // Fails when the comma after is always the one taken (last), or the line stays.
  [Theory]
  [InlineData(
    "{\n  \"a\": 1,\n  \"b\": 2,\n  \"c\": 3\n}\n",
    "b",
    "{\n  \"a\": 1,\n  \"c\": 3\n}\n"
  )]
  [InlineData("{\n\t\"a\": 1,\n\t\"b\": 2\n}", "a", "{\n\t\"b\": 2\n}")]
  [InlineData(
    "{\r\n  \"a\": 1, // about a\r\n  \"b\": 2 // about b\r\n}",
    "b",
    "{\r\n  \"a\": 1 // about a\r\n}"
  )]
  [InlineData("{\n  \"a\": 1\n}", "a", "{\n}")]
  [InlineData("{\"a\": 1}", "a", "{}")]
  [InlineData("{\"a\": 1, \"b\": 2, \"c\": 3}", "b", "{\"a\": 1, \"c\": 3}")]
  [InlineData("{\"a\": 1, \"b\": 2}", "a", "{\"b\": 2}")]
  [InlineData("{\"a\": 1, \"b\": 2}", "b", "{\"a\": 1}")]
  [InlineData(
    "{\n  \"a\": 1, \"b\": 2,\n  \"c\": 3\n}",
    "b",
    "{\n  \"a\": 1,\n  \"c\": 3\n}"
  )]
  public void A_removed_member_takes_its_comma_and_line(
    string text,
    string key,
    string expected
  ) => Assert.Equal(expected, Drop(text, key));

  // Fails when a number is written in its shortest form where the array has decimal points.
  [Fact]
  public void A_number_is_written_as_the_values_beside_it() {
    Assert.Equal(
      "[1.0, 6.0]",
      JsonEdit.SetValue(Doc("[1.0, 2]"), "/1", new JValue(6)).Text
    );
    Assert.Equal(
      "[1, 6]",
      JsonEdit.SetValue(Doc("[1, 2]"), "/1", new JValue(6.0)).Text
    );
    Assert.Equal(
      "[1.0, 6.0]",
      JsonEdit.InsertItem(Doc("[1.0]"), "", 1, new JValue(6)).Text
    );
  }

  // Fails when a container put beside one that spans lines is written on one line, or with an
  // indent that is not the file's.
  [Fact]
  public void An_item_takes_the_form_of_the_one_before_it() {
    Assert.Equal(
      "{\n\t\"a\": [\n\t\t{\n\t\t\t\"x\": 1\n\t\t},\n\t\t{\n\t\t\t\"x\": 2\n\t\t}\n\t]\n}",
      JsonEdit
        .InsertItem(
          Doc("{\n\t\"a\": [\n\t\t{\n\t\t\t\"x\": 1\n\t\t}\n\t]\n}"),
          "/a",
          1,
          new JObject { ["x"] = 2 }
        )
        .Text
    );
    Assert.Equal(
      "[\n  0,\n  1\n]",
      JsonEdit.InsertItem(Doc("[\n  1\n]"), "", 0, new JValue(0)).Text
    );
    Assert.Equal(
      "[0, 1]",
      JsonEdit.InsertItem(Doc("[1]"), "", 0, new JValue(0)).Text
    );
  }

  // Fails when a removed item of an array keeps its comma, or a renamed key moves or loses its
  // value.
  [Fact]
  public void An_item_is_removed_and_a_key_renamed_in_place() {
    Assert.Equal("[1, 3]", JsonEdit.RemoveItem(Doc("[1, 2, 3]"), "/1").Text);
    Assert.Equal(
      "{\"a/b\": 1,  \"c\":   2}",
      JsonEdit.RenameKey(Doc("{\"a/b\": 1,  \"b\":   2}"), "/b", "c").Text
    );
    Assert.Throws<System.ArgumentException>(() =>
      JsonEdit.RenameKey(Doc("{\"a\": 1, \"b\": 2}"), "/a", "b")
    );
  }

  // Fails when an edit that names no place, or a present key, is made.
  [Fact]
  public void An_edit_that_has_no_place_throws() {
    var value = new JValue(1);

    Assert.Throws<System.ArgumentException>(() =>
      JsonEdit.InsertMember(Doc("{\"a\": 1}"), "", "a", value)
    );
    Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() =>
      JsonEdit.InsertMember(Doc("[1]"), "", "a", value)
    );
    Assert.Throws<System.ArgumentOutOfRangeException>(() =>
      JsonEdit.InsertItem(Doc("[]"), "", 1, value)
    );
    Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() =>
      JsonEdit.RemoveItem(Doc("[1]"), "/1")
    );
  }
}
