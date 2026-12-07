namespace XamlEdit.Tests;

public class SkeletonTests
{
    [Fact]
    public void LibraryLoads() => Assert.Equal("XamlEdit", typeof(XamlEditor).Assembly.GetName().Name);
}
