namespace XamlEdit.Tests;

/// <summary>
/// M5 check on real files: for every element of every sample XAML file, each edit changes only bytes inside that
/// element's start tag, the result still parses, and set-then-remove gives back the original file byte for byte.
/// </summary>
public class RoundTripTests
{
    public static TheoryData<string> Files()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(d!.FullName, "check.sh"))) d = d.Parent;
        return new TheoryData<string>(Directory.GetFiles(Path.Combine(d.FullName, "samples"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Order());
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void EveryEditIsLocalAndReversible(string path)
    {
        var original = File.ReadAllText(path);
        var doc = XamlDocument.Parse(original);
        foreach (var element in doc.Root.DescendantsAndSelf())
        {
            // add a new attribute, then remove it
            var added = XamlEditor.Apply(original, XamlEditor.SetAttribute(doc, element, "Tag", "probe & <x>"));
            AssertChangeInsideStartTag(original, added, element);
            var addedDoc = XamlDocument.Parse(added);
            var same = addedDoc.FindElement(element.Line, element.Column);
            Assert.Equal("probe & <x>", XamlEditor.Unescape(same.Attribute("Tag")!.RawValue));
            Assert.Equal(original, XamlEditor.Apply(added, XamlEditor.RemoveAttribute(addedDoc, same, "Tag")!.Value));

            // change every existing attribute to a new value and back
            foreach (var a in element.Attributes)
            {
                var changed = XamlEditor.Apply(original, XamlEditor.SetAttribute(doc, element, a.Name, "42"));
                AssertChangeInsideStartTag(original, changed, element);
                var changedDoc = XamlDocument.Parse(changed);
                var back = XamlEditor.SetAttribute(changedDoc, changedDoc.FindElement(element.Line, element.Column), a.Name, XamlEditor.Unescape(a.RawValue));
                Assert.Equal(original, XamlEditor.Apply(changed, back));
            }
        }
    }

    private static void AssertChangeInsideStartTag(string before, string after, XamlElement element)
    {
        var prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix]) prefix++;
        var suffix = 0;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix && before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        Assert.InRange(prefix, element.NameStart, element.StartTagEnd);
        Assert.InRange(before.Length - suffix, element.NameStart, element.StartTagEnd);
    }
}
