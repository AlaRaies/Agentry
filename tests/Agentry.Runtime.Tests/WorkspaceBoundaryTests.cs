using Agentry.Runtime.Workspaces;

namespace Agentry.Runtime.Tests;

[TestClass]
public sealed class WorkspaceBoundaryTests
{
    [TestMethod]
    [DataRow(@"..\outside.txt")]
    [DataRow(@".git\config")]
    [DataRow(@".agentry\access-token")]
    [DataRow(@".env.local")]
    [DataRow(@"C:\outside.txt")]
    [DataRow(@"src\file.txt:secret")]
    [DataRow(@".git.\config")]
    [DataRow(@".git \config")]
    [DataRow(@"config\secrets.json")]
    [DataRow(@"keys\identity.pem")]
    public void Resolve_ShouldRejectUnapprovedPaths_WhenAPathEscapesOrTargetsPrivateData(string path)
    {
        // Arrange
        var root = Path.Combine(Path.GetTempPath(), "agentry-boundary");

        // Act
        var exception = Assert.ThrowsExactly<UnauthorizedAccessException>(() => WorkspaceBoundary.Resolve(root, path));

        // Assert
        Assert.IsNotNull(exception);
    }
}
