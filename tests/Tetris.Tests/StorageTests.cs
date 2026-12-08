using System.Security.AccessControl;
using System.Security.Principal;
using Tetris.Core;

namespace Tetris.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "CourseTetrisTests", Guid.NewGuid().ToString("N"));
    private string SavePath => Path.Combine(directory, "highscore.xml");
    private XmlHighScoreStore Store => new(SavePath);

    [Fact]
    public void MissingSaveReturnsZeroAndCreatesDirectoryOnSave()
    {
        Assert.Equal(new StorageResult(0), Store.Load());
        Assert.True(Store.Save(100).Success);
        Assert.Equal(100, new XmlHighScoreStore(SavePath).Load().Score);
        Assert.Contains("<HighScore", File.ReadAllText(SavePath));
    }

    [Fact]
    public void SaveNeverLowersExistingHighScoreAndKeepsBackup()
    {
        Assert.True(Store.Save(400).Success); Assert.True(Store.Save(100).Success);
        Assert.Equal(400, Store.Load().Score); Assert.True(File.Exists(SavePath + ".bak"));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Theory]
    [InlineData("not xml")]
    [InlineData("<HighScore><Version>1</Version><Score>-1</Score></HighScore>")]
    [InlineData("<HighScore><Version>2</Version><Score>100</Score></HighScore>")]
    [InlineData("<HighScore><Score>999999999999999999999999</Score></HighScore>")]
    [InlineData("<!DOCTYPE a [<!ENTITY x SYSTEM 'file:///never-read'>]><HighScore><Score>&x;</Score></HighScore>")]
    public void CorruptOrInvalidSaveIsRecoverable(string contents)
    {
        Directory.CreateDirectory(directory); File.WriteAllText(SavePath, contents);
        Assert.False(Store.Load().Success); Assert.Equal(0, Store.Load().Score);
        Assert.True(Store.Save(300).Success); Assert.Equal(300, Store.Load().Score);
    }

    [Fact]
    public void OversizedXmlIsRejectedWithoutParsingIt()
    {
        Directory.CreateDirectory(directory); File.WriteAllText(SavePath, new string('x', 5000));
        Assert.False(Store.Load().Success);
    }

    [Fact]
    public void CorruptPrimaryRecoversBackupAndCanBeRepaired()
    {
        Store.Save(100); Store.Save(200); File.WriteAllText(SavePath, "broken");
        Assert.Equal(100, Store.Load().Score); Assert.False(Store.Load().Success);
        Assert.True(Store.Save(150).Success); Assert.Equal(150, Store.Load().Score);
    }

    [Fact]
    public void LockedFileReportsFailureAndRetryWorks()
    {
        Store.Save(100);
        using (var locked = new FileStream(SavePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(Store.Load().Success);
            Assert.False(Store.Save(500).Success);
        }
        Assert.True(Store.Save(500).Success); Assert.Equal(500, Store.Load().Score);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public void ReadonlyFileReportsFailureWithoutLosingOldScore()
    {
        if (!OperatingSystem.IsWindows()) return;
        Store.Save(100); File.SetAttributes(SavePath, FileAttributes.ReadOnly);
        try { Assert.False(Store.Save(300).Success); Assert.Equal(100, Store.Load().Score); }
        finally { File.SetAttributes(SavePath, FileAttributes.Normal); }
        Assert.True(Store.Save(300).Success);
    }

    [Fact]
    public void ReadonlyDirectoryReportsFailureAndRecoversAfterPermissionRestored()
    {
        if (!OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(directory);
        var info = new DirectoryInfo(directory);
        var denied = info.GetAccessControl();
        var identity = WindowsIdentity.GetCurrent().User!;
        var rule = new FileSystemAccessRule(identity,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        denied.AddAccessRule(rule);
        info.SetAccessControl(denied);
        try { Assert.False(Store.Save(200).Success); }
        finally { denied.RemoveAccessRuleSpecific(rule); info.SetAccessControl(denied); }
        Assert.True(Store.Save(200).Success);
    }

    [Fact]
    public void DirectoryWhereFileShouldBeDoesNotCrash()
    {
        Directory.CreateDirectory(SavePath);
        Assert.False(Store.Load().Success); Assert.False(Store.Save(300).Success);
    }

    [Fact]
    public void NegativeScoreCannotBePersisted()
    {
        Assert.False(Store.Save(-1).Success); Assert.False(File.Exists(SavePath));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
