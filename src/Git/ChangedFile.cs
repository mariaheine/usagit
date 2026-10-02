namespace Usagit;

/// <summary>A file changed in a commit. Status is git's letter (M, A, D, …) or R/C plus a similarity score.</summary>
public sealed record ChangedFile (string Hash, string Status, string Path, string? OrigPath)
{
    public string Display => OrigPath is null ? $"{Status[0]}  {Path}" : $"{Status[0]}  {OrigPath} → {Path}";

    /// <summary>Parses `git diff-tree --no-commit-id -r --root --name-status -z &lt;hash&gt;`.</summary>
    public static List<ChangedFile> ParseDiffTree (string hash, string raw)
    {
        List<ChangedFile> files = [];
        string[] parts = raw.Split ('\0', StringSplitOptions.RemoveEmptyEntries);

        for (int i = 0; i + 1 < parts.Length; i++)
        {
            string status = parts[i];
            if (status[0] is 'R' or 'C' && i + 2 < parts.Length)     // rename/copy: status, old path, new path
            {
                files.Add (new ChangedFile (hash, status, parts[i + 2], parts[i + 1]));
                i += 2;
            }
            else
            {
                files.Add (new ChangedFile (hash, status, parts[i + 1], null));
                i += 1;
            }
        }
        return files;
    }
}
