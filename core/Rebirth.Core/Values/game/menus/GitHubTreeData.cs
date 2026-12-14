namespace Rebirth.Values;

/// <summary>A commit as GitHub's API gives it, of all it gives: its hash and its tree's (#4860).</summary>
[Rebirth.Json.JsonSerializable]
[Rebirth.Json.JsonTolerant]
public sealed partial class GitHubCommitData
{
    /// <summary>Its hash.</summary>
    public string Sha { get; set; } = "";

    /// <summary>What it is: the tree it holds.</summary>
    public GitHubCommitBodyData Commit { get; set; } = new();
}

/// <summary>What a commit is, of all GitHub gives of it: its tree.</summary>
[Rebirth.Json.JsonSerializable]
[Rebirth.Json.JsonTolerant]
public sealed partial class GitHubCommitBodyData
{
    /// <summary>The tree of the repository's files at the commit.</summary>
    public GitHubTreeRefData Tree { get; set; } = new();
}

/// <summary>A tree a commit names: its hash.</summary>
[Rebirth.Json.JsonSerializable]
[Rebirth.Json.JsonTolerant]
public sealed partial class GitHubTreeRefData
{
    /// <summary>Its hash.</summary>
    public string Sha { get; set; } = "";
}

/// <summary>A git tree, a folder, as GitHub's API gives it: what is in it, and whether GitHub gave all of it.</summary>
[Rebirth.Json.JsonSerializable]
[Rebirth.Json.JsonTolerant]
public sealed partial class GitHubTreeData
{
    /// <summary>Its hash.</summary>
    public string Sha { get; set; } = "";

    /// <summary>What is in it; asked for whole, everything beneath it.</summary>
    public List<GitHubTreeEntryData> Tree { get; set; } = [];

    /// <summary>Whether GitHub left some of it out, as it does past its limit.</summary>
    public bool Truncated { get; set; }
}

/// <summary>A file or folder in a git tree: where it lies, which it is, its hash, and a file's size.</summary>
[Rebirth.Json.JsonSerializable]
[Rebirth.Json.JsonTolerant]
public sealed partial class GitHubTreeEntryData
{
    /// <summary>Its path in the tree, '/' between its folders.</summary>
    public string Path { get; set; } = "";

    /// <summary>What it is: <c>blob</c> a file, <c>tree</c> a folder, <c>commit</c> a submodule.</summary>
    public string Type { get; set; } = "";

    /// <summary>Its git hash: of a file, the SHA-1 of "blob", its length, a zero byte, and its bytes.</summary>
    public string Sha { get; set; } = "";

    /// <summary>A file's size in bytes, which a download of it is measured against (#4926); a folder has none.</summary>
    public long? Size { get; set; }
}

/// <summary>A repository as GitHub's API gives it, of all it gives: its name as GitHub writes it, <c>owner/repository</c>.</summary>
[Rebirth.Json.JsonSerializable]
[Rebirth.Json.JsonTolerant]
public sealed partial class GitHubRepositoryData
{
    /// <summary>Its owner's name and its own, as GitHub writes them, whatever case they were asked for in.</summary>
    public string FullName { get; set; } = "";
}
