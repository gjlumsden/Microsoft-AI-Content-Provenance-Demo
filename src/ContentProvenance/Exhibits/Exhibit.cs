namespace ContentProvenance.Exhibits;

public sealed record Exhibit(
    string Key, string Number, string Heading, string HumanTitle, string Author,
    string Source, string License, string LicenseUrl, string HumanFile, string Generator,
    string GeneratedFile, string Accept);
