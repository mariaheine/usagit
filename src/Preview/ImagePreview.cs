using System.ComponentModel;
using System.Buffers.Binary;

namespace Usagit;

/// <summary>
///     Image files in the preview: the picture drawn with chafa instead of delta's "Binary files differ". A changed image
///     shows its before and after stacked, a new one only after, a deleted one only before.
/// </summary>
public static class ImagePreview
{
    // What chafa reads (chafa --version lists its loaders)
    private static readonly HashSet<string> Extensions =
        new ([".png", ".jpg", ".jpeg", ".gif", ".webp", ".avif", ".svg", ".tif", ".tiff", ".qoi"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The image path of a target that gets a picture preview, null for everything else.</summary>
    public static string? ImagePath (PreviewTarget target) => target switch
    {
        PreviewTarget.Unstaged u => u.Path,
        PreviewTarget.Staged s => s.Path,
        PreviewTarget.Untracked n => n.Path,
        PreviewTarget.CommitFile c => c.Path,
        PreviewTarget.StashFileDiff f => f.Path,
        _ => null
    } is { } path && Extensions.Contains (Path.GetExtension (path)) ? path : null;

    /// <summary>The picture(s) as ANSI text, or null when chafa is missing or can't draw them (the diff is shown then).</summary>
    public static async Task<string?> RenderAsync (PreviewTarget target, string path, int width, int height, CancellationToken ct)
    {
        (byte[]? before, byte[]? after) = target switch
        {
            // Not staged: the index version against the file on disk
            PreviewTarget.Unstaged => (await GitBlob ($":{path}", ct), Disk (path)),
            // Staged: HEAD against the index (a staged rename was called something else in HEAD)
            PreviewTarget.Staged s => (await GitBlob ($"HEAD:{s.OrigPath ?? path}", ct), await GitBlob ($":{path}", ct)),
            // A commit against its first parent, like its diff (a merge: against the branch it was merged into)
            PreviewTarget.CommitFile c => (await GitBlob ($"{c.Hash}^:{c.OrigPath ?? path}", ct), await GitBlob ($"{c.Hash}:{path}", ct)),
            // A stash's untracked files sit in its third parent; tracked ones compare with where the stash was made
            PreviewTarget.StashFileDiff { IsUntracked: true } f => (null, await GitBlob ($"{f.Hash}^3:{path}", ct)),
            PreviewTarget.StashFileDiff f => (await GitBlob ($"{f.Hash}^1:{path}", ct), await GitBlob ($"{f.Hash}:{path}", ct)),
            _ => (null, Disk (path))
        };
        if (before is not null && after is not null && before.AsSpan ().SequenceEqual (after))
        {
            before = null;                              // only the mode changed: one picture is enough
        }

        List<(string Label, byte[] Bytes)> sides = [];
        if (before is not null)
        {
            sides.Add ((after is null ? "deleted" : "before", before));
        }
        if (after is not null)
        {
            sides.Add ((before is null ? "new" : "after", after));
        }
        if (sides.Count == 0)
        {
            return null;
        }

        const string reset = "\x1b[0m", bold = "\x1b[1m", dim = "\x1b[2m";
        // Header (path + blank line), then a label line per picture, and a blank line between two pictures
        int rows = Math.Max (3, (height - 2 - sides.Count - (sides.Count - 1)) / sides.Count);
        List<string> parts = [$"{bold}{path}{reset}"];
        foreach ((string label, byte[] bytes) in sides)
        {
            string? picture = await ChafaAsync (bytes, width, rows, ct);
            if (picture is null)
            {
                return null;
            }
            parts.Add ($"{dim}{label} · {Describe (bytes)}{reset}\n{picture.TrimEnd ('\n')}");
        }
        return string.Join ("\n\n", parts);
    }

    private static byte[]? Disk (string path) => File.Exists (path) ? File.ReadAllBytes (path) : null;

    /// <summary>`git show <rev>:<path>`; null when that version doesn't exist (a new or deleted file).</summary>
    private static async Task<byte[]?> GitBlob (string spec, CancellationToken ct)
    {
        ProcessResult r = await ProcessRunner.RunAsync ("git", ["show", spec], ct: ct);
        return r.Ok ? r.StdOut : null;
    }

    private static async Task<string?> ChafaAsync (byte[] image, int width, int height, CancellationToken ct)
    {
        try
        {
            // "-" reads the picture from stdin, so versions that only exist in git need no temp file.
            // --animate=off: a gif shows its first frame
            ProcessResult r = await ProcessRunner.RunAsync (
                "chafa", ["--format=symbols", "--colors=full", "--animate=off", $"--size={width}x{height}", "-"], image, ct);
            return r.Ok ? r.Text : null;
        }
        catch (Win32Exception)
        {
            return null;                                // chafa isn't installed
        }
    }

    /// <summary>"64×64 · 3.1 KB": the size in pixels for PNG and GIF (read from their header), and in bytes.</summary>
    private static string Describe (byte[] b)
    {
        string bytes = b.Length switch
        {
            < 1024 => $"{b.Length} B",
            < 1024 * 1024 => $"{b.Length / 1024.0:0.#} KB",
            _ => $"{b.Length / (1024.0 * 1024):0.#} MB"
        };
        // PNG: width and height are big-endian at 16 and 20; GIF: little-endian at 6 and 8
        (int w, int h)? size = b.Length >= 24 && b[0] == 0x89 && b[1] == (byte) 'P'
            ? (BinaryPrimitives.ReadInt32BigEndian (b.AsSpan (16)), BinaryPrimitives.ReadInt32BigEndian (b.AsSpan (20)))
            : b.Length >= 10 && b[0] == (byte) 'G' && b[1] == (byte) 'I' && b[2] == (byte) 'F'
                ? (BinaryPrimitives.ReadUInt16LittleEndian (b.AsSpan (6)), BinaryPrimitives.ReadUInt16LittleEndian (b.AsSpan (8)))
                : null;
        return size is { } s ? $"{s.w}×{s.h} · {bytes}" : bytes;
    }
}
