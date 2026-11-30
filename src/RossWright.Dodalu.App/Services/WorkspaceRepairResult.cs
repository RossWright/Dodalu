namespace RossWright.Dodalu.App.Services;

public sealed class WorkspaceRepairResult
{
    public string ProjectRoot { get; init; } = "";
    public List<string> Created { get; } = [];
    public List<string> Updated { get; } = [];
    public List<string> Existing { get; } = [];

    public bool Changed => Created.Count > 0 || Updated.Count > 0;

    public string Summary
    {
        get
        {
            if (!Changed)
            {
                return "Dodalu board checked. No missing files were found.";
            }

            return $"Dodalu board repaired. Created {Created.Count}, updated {Updated.Count}.";
        }
    }

    public void MarkCreated(string relativePath)
    {
        Created.Add(relativePath);
    }

    public void MarkUpdated(string relativePath)
    {
        Updated.Add(relativePath);
    }

    public void MarkExisting(string relativePath)
    {
        Existing.Add(relativePath);
    }
}
