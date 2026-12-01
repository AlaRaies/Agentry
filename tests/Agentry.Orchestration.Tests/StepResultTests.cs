namespace Agentry.Orchestration.Tests;

[TestClass]
public sealed class StepResultTests
{
    [TestMethod]
    public void StepResult_ShouldPreserveArtifactLinks_WhenSourceCollectionChanges()
    {
        // Arrange
        var artifactLinks = new List<string> { @"changes\patch.diff" };
        var result = new StepResult("Change prepared.", StepOutcome.Completed, artifactLinks);

        // Act
        artifactLinks[0] = @"unrelated\other.diff";
        artifactLinks.Add(@"reports\tests.xml");

        // Assert
        CollectionAssert.AreEqual(new[] { @"changes\patch.diff" }, result.ArtifactLinks.ToArray());
    }

    [TestMethod]
    public void StepResult_ShouldRejectMissingMessage_WhenMessageIsNull()
    {
        // Arrange
        const StepOutcome outcome = StepOutcome.Completed;

        // Act
        var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new StepResult(null!, outcome));

        // Assert
        Assert.AreEqual("message", exception.ParamName);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void StepResult_ShouldRejectUndefinedOutcome_WhenOutcomeIsNotDeclared(int value)
    {
        // Arrange
        var outcome = (StepOutcome)value;

        // Act
        var exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StepResult("Result.", outcome));

        // Assert
        Assert.AreEqual("outcome", exception.ParamName);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t")]
    public void StepResult_ShouldRejectBlankArtifactLinks_WhenAReferenceIsBlank(string artifactLink)
    {
        // Arrange
        var artifactLinks = new[] { @"changes\patch.diff", artifactLink };

        // Act
        var exception = Assert.ThrowsExactly<ArgumentException>(
            () => new StepResult("Change prepared.", StepOutcome.Completed, artifactLinks));

        // Assert
        Assert.AreEqual("artifactLinks", exception.ParamName);
    }
}
