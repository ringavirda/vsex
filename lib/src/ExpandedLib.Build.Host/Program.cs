using System.IO;
using System.Reflection;
using ExpandedLib.Testing;

// Arguments: the built mod dll, its asset domain, its assets folder, and a folder for what the build
// step reads: lists of one path below assets per line, and the shipped files.
Assembly mod = Assembly.LoadFrom(Path.GetFullPath(args[0]));
string lists = Path.GetFullPath(args[3]);
string shippedList = Path.Combine(lists, "shipped.txt");
string[] before = File.Exists(shippedList)
  ? File.ReadAllLines(shippedList)
  : [];
var (written, created, leftOut, shipped) = DefinitionBuild.Run(
  mod,
  args[1],
  Path.GetFullPath(args[2]),
  Path.Combine(lists, "shipped")
);
foreach (string path in written)
  System.Console.WriteLine("Expanded definition written: " + path);
Directory.CreateDirectory(lists);
File.WriteAllLines(Path.Combine(lists, "created.txt"), created);
File.WriteAllLines(Path.Combine(lists, "withheld.txt"), leftOut);
File.WriteAllLines(shippedList, shipped);

// An output still holding the shipped copy of a file that no longer needs one.
File.WriteAllLines(
  Path.Combine(lists, "restored.txt"),
  System.Linq.Enumerable.Except(before, shipped)
);
