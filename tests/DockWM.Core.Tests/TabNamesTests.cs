#nullable enable
using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class TabNamesTests
{
    [Theory]
    [InlineData("Editor"," Suite ","editor","Editor")]
    [InlineData(" Editor "," ","editor","Editor")]
    [InlineData(" "," Suite ","editor","Suite")]
    [InlineData(null,null,"myEditor","myEditor")]
    [InlineData(null," ",null,"Application")]
    public void DefaultLabelUsesFirstAvailableName(string? description,string? product,string? process,string expected)
        => Assert.Equal(expected,TabNames.DefaultName(description,product,process));

    [Fact]
    public void ArgumentShortcutsRequireAnIdAndDirectTargetsUseFullPaths()
    {
        var catalog=new AppCatalog();
        catalog.Add("Console","default",@"C:\Tools\host.exe",false);
        catalog.Add("Special","custom",@"C:\Tools\host.exe",true);
        catalog.Add("Packaged","app!main",null,false);
        Assert.Equal("Special",catalog.FromId("custom"));
        Assert.Equal("Packaged",catalog.FromId("app!main"));
        Assert.Equal("Console",catalog.FromPath(@"c:\TOOLS\host.exe"));
        Assert.Null(catalog.FromPath(@"D:\Tools\host.exe"));
    }

    [Fact]
    public void ConflictingEntriesNeverGuessByEnumerationOrder()
    {
        var catalog=new AppCatalog();
        catalog.Add("First","one","path",false);
        catalog.Add("Second","two","path",false);
        catalog.Add("First","one","path",false);
        Assert.Null(catalog.FromPath("path"));
        Assert.Equal("First",catalog.FromId("one"));
        catalog.Add("Other","one",null,false);
        Assert.Null(catalog.FromId("one"));
    }

    [Fact]
    public void NamesAreIndependentAndSessionLocal()
    {
        var names=new TabNames();
        names.Set(1,"  Project A  ");
        names.Set(2,"Project B");
        Assert.Equal("Project A",names.Get(1));
        names.Forget(1);
        Assert.Null(names.Get(1));
        Assert.Equal("Project B",names.Get(2));
        Assert.Null(new TabNames().Get(2));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void EmptyLabelRestoresDefault(string text)
    {
        var names=new TabNames();
        names.Set(1,"First");
        names.Set(1,"Second");
        Assert.Equal("Second",names.Get(1));
        names.Set(1,text);
        Assert.Null(names.Get(1));
    }
}
