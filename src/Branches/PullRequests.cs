using System.ComponentModel;
using System.Text.Json;

namespace Usagit;

/// <summary>A pull request on GitHub, as the branch list needs it. State is OPEN, CLOSED or MERGED.</summary>
public sealed record PullRequestInfo (int Number, string State, string HeadCommit, string Url)
{
    public bool IsOpen => State == "OPEN";
    public bool IsMerged => State == "MERGED";
}

/// <summary>Pull requests through the GitHub CLI (gh): listing them for the branch list, and creating one.</summary>
public static class PullRequests
{
    /// <summary>
    ///     Null when gh can be used here, otherwise why not (no GitHub remote, gh not installed). Not logged in shows up
    ///     as gh's own error when creating the PR. Quick checks only: this runs on the UI thread.
    /// </summary>
    public static string? WhyNot (string? remote)
    {
        if (remote is null)
        {
            return "This repo has no remote to push to.";
        }
        if (!GitSync.Run ("remote", "get-url", remote).Output.Contains ("github.com"))
        {
            return $"{remote} isn't on GitHub, and pull requests go through the GitHub CLI (gh).";
        }
        bool installed = (Environment.GetEnvironmentVariable ("PATH") ?? "")
            .Split (Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any (dir => File.Exists (Path.Combine (dir, "gh")));
        return installed ? null : "Pull requests need the GitHub CLI (gh), which isn't installed.";
    }

    /// <summary>
    ///     The repo's pull requests by branch name: the open one if there is one, otherwise the newest. Empty when gh is
    ///     missing, offline, or the repo isn't on GitHub.
    /// </summary>
    public static async Task<Dictionary<string, PullRequestInfo>> ListAsync (CancellationToken ct)
    {
        Dictionary<string, PullRequestInfo> byBranch = [];
        ProcessResult r;
        try
        {
            r = await ProcessRunner.RunAsync (
                "gh", ["pr", "list", "--state", "all", "--limit", "200", "--json", "number,state,headRefName,headRefOid,url"], ct: ct);
        }
        catch (Win32Exception)
        {
            return byBranch;                            // gh isn't installed
        }
        if (!r.Ok)
        {
            return byBranch;
        }

        using JsonDocument json = JsonDocument.Parse (r.StdOut);
        foreach (JsonElement pr in json.RootElement.EnumerateArray ())     // newest first
        {
            string branch = pr.GetProperty ("headRefName").GetString () ?? "";
            PullRequestInfo info = new (
                pr.GetProperty ("number").GetInt32 (),
                pr.GetProperty ("state").GetString () ?? "",
                pr.GetProperty ("headRefOid").GetString () ?? "",
                pr.GetProperty ("url").GetString () ?? "");
            if (!byBranch.TryGetValue (branch, out PullRequestInfo? known) || (info.IsOpen && !known.IsOpen))
            {
                byBranch[branch] = info;
            }
        }
        return byBranch;
    }

    /// <summary>
    ///     Pushes the branch if it needs it, then creates the pull request. Returns the PR's URL, or the error.
    /// </summary>
    public static async Task<(bool Ok, string Message)> CreateAsync (PullRequestRequest req, CancellationToken ct)
    {
        if (req.Push)
        {
            ProcessResult push = await ProcessRunner.RunAsync ("git", ["push", "-u", req.Remote, req.Branch], ct: ct);
            if (!push.Ok)
            {
                return (false, $"git push failed:\n{push.StdErr.Trim ()}");
            }
        }

        List<string> args = ["pr", "create", "--head", req.Branch, "--title", req.Title, "--body-file", "-"];
        if (req.Base is not null)
        {
            args.AddRange (["--base", req.Base]);
        }
        ProcessResult create = await ProcessRunner.RunAsync ("gh", args, System.Text.Encoding.UTF8.GetBytes (req.Body), ct);
        // gh prints the new PR's URL as its last line
        string url = create.Text.Trim ().Split ('\n').LastOrDefault ()?.Trim () ?? "";
        return create.Ok ? (true, url) : (false, create.StdErr.Trim ().Length > 0 ? create.StdErr.Trim () : create.Text.Trim ());
    }

    /// <summary>Opens a pull request in the browser (gh pr view --web), without waiting for it.</summary>
    public static void OpenInBrowser (string urlOrNumber) =>
        _ = Task.Run (async () =>
        {
            try { await ProcessRunner.RunAsync ("gh", ["pr", "view", urlOrNumber, "--web"]); } catch (Win32Exception) { }
        });
}
