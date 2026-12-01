namespace Agentry.Orchestration;

internal static class ArtifactReferences
{
    internal static IReadOnlyList<string> Copy(IReadOnlyList<string>? artifactLinks)
    {
        if (artifactLinks is null)
        {
            return Array.Empty<string>();
        }

        var links = artifactLinks.ToArray();

        foreach (var link in links)
        {
            if (string.IsNullOrWhiteSpace(link))
            {
                throw new ArgumentException("Artifact links must not be null or whitespace.", nameof(artifactLinks));
            }
        }

        return Array.AsReadOnly(links);
    }
}
