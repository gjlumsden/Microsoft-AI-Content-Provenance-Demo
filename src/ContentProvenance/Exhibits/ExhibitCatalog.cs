namespace ContentProvenance.Exhibits;

public static class ExhibitCatalog
{
    private const string ShareAlike3 = "https://creativecommons.org/licenses/by-sa/3.0/";
    private const string ShareAlike4 = "https://creativecommons.org/licenses/by-sa/4.0/";

    public static IReadOnlyList<Exhibit> All { get; } =
    [
        new("image", "01", "Image", "Fronalpstock", "Hannes Röst",
            "https://commons.wikimedia.org/wiki/File:Fronalpstock_big.jpg",
            "CC BY-SA 3.0", ShareAlike3, "fronalpstock.jpg", "Microsoft Foundry",
            "foundry-landscape.png", ".jpg,.jpeg,.png,.gif,.webp"),
        new("text", "02", "Text", "2005 Atlantic hurricane season", "Wikipedia contributors",
            "https://en.wikipedia.org/w/index.php?title=2005_Atlantic_hurricane_season&oldid=218080365",
            "CC BY-SA 4.0", ShareAlike4, "hurricane-season.txt", "Microsoft Foundry",
            "foundry-passage.txt", ""),
        new("audio", "03", "Audio", "Spoken Wikipedia", "AustinTi and Wikipedia contributors",
            "https://commons.wikimedia.org/wiki/File:En-1878_North_Lancashire_by-election-article.ogg",
            "CC BY-SA 3.0", ShareAlike3, "spoken-wikipedia.mp3", "Azure Speech",
            "speech-reading.wav", ".mp3,.wav,.mp4"),
        new("video", "04", "Video", "Flower clip", "MDN Web Docs",
            "https://github.com/mdn/interactive-examples/blob/9991b045e1561681d3ffc66215b92f68531ec97b/live-examples/media/cc0-videos/flower.mp4",
            "CC0 1.0", "https://creativecommons.org/publicdomain/zero/1.0/",
            "flower.mp4", "Azure Speech", "speech-avatar.mp4", ".mp4"),
        new("document", "05", "Documents", "Atlantic hurricane season", "Wikipedia contributors",
            "https://en.wikipedia.org/w/index.php?title=2005_Atlantic_hurricane_season&oldid=218080365",
            "CC BY-SA 4.0", ShareAlike4, "hurricane-season.docx", "Microsoft 365 Copilot",
            "copilot-document.docx", ".docx,.docm,.dotx,.dotm,.xlsx,.xlsm,.xltx,.xltm,.pptx,.pptm," +
            ".potx,.potm,.ppsx,.ppsm,.vsdx,.vsdm,.odt,.ods,.odp,.pdf,.xps,.html,.htm,.rtf")
    ];

    public static Exhibit Default => All[0];

    public static Exhibit? Find(string? key) => key is null
        ? Default
        : All.FirstOrDefault(exhibit => exhibit.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
