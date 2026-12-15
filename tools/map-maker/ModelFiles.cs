namespace MapMaker;

/// <summary>
/// The files of Map Rando's map generator that making a map takes: its trained model, its list of the rooms, and the ways
/// through them its model is told of. They are its authors', and none is kept in this repository: each is fetched from
/// where they publish it, into a folder Git ignores, the first time it is wanted.
/// </summary>
internal sealed class ModelFiles
{
    /// <summary>The model its authors published last, and map-gen at the commit this was written to.</summary>
    private const string Model = "https://f004.backblazeb2.com/file/map-rando-artifacts/map-gen-models/2026-09-06T14:27:50.485558-zebes-testing-round_29746.safetensors";
    private const string Source = "https://raw.githubusercontent.com/blkerby/map-gen/8babbcc07d66033cc14f4c7c18a53e32401c5a77/";

    private ModelFiles(string folder) =>
        (Weights, Rooms, StartWays) = (Path.Combine(folder, "model.safetensors"), Path.Combine(folder, "zebes.json"), Path.Combine(folder, "initial-item-graph.json"));

    /// <summary>The model's numbers.</summary>
    public string Weights { get; }

    /// <summary>The rooms ("room_definitions/zebes.json").</summary>
    public string Rooms { get; }

    /// <summary>The ways through the rooms with nothing found ("data/initial-item-graph.json").</summary>
    public string StartWays { get; }

    /// <summary>The files in <paramref name="folder"/>, those not there yet fetched.</summary>
    public static ModelFiles In(string folder)
    {
        var files = new ModelFiles(folder);
        _ = Directory.CreateDirectory(folder);
        // No bound on how long it may take: the model is half a gigabyte.
        using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        foreach ((string path, string from) in ((string, string)[])[(files.Weights, Model), (files.Rooms, Source + "room_definitions/zebes.json"), (files.StartWays, Source + "data/initial-item-graph.json")])
        {
            if (File.Exists(path))
                continue;
            Console.WriteLine($"fetching {from}");
            string part = path + ".part";
            using (HttpResponseMessage response = client.Send(new HttpRequestMessage(HttpMethod.Get, from), HttpCompletionOption.ResponseHeadersRead))
            {
                _ = response.EnsureSuccessStatusCode();
                using Stream body = response.Content.ReadAsStream();
                using FileStream file = File.Create(part);
                body.CopyTo(file);
            }

            File.Move(part, path, overwrite: true);
        }

        return files;
    }
}
