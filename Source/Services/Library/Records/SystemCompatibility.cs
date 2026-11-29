namespace TreasureChest.Source.Services.Library.Records;

public readonly record struct SystemCompatibility(
    bool Windows,
    bool Linux
);