using System.Text.Json;
using GentooBuildFarm.Models;

namespace GentooBuildFarm.Services;

public static class EbuildMetadataMapper
{
    public static void Apply(PackageVersion version, EbuildMetadata metadata)
    {
        version.Description = metadata.Description;
        version.Homepage = metadata.Homepage;
        version.Slot = metadata.Slot;
        version.Eapi = metadata.Eapi;
        version.License = metadata.License;
        version.Keywords = metadata.Keywords;
        version.Iuse = metadata.Iuse;
        version.Depend = metadata.Depend;
        version.Bdepend = metadata.Bdepend;
        version.Rdepend = metadata.Rdepend;
        version.Pdepend = metadata.Pdepend;
        version.UnparsedMetadata = JsonSerializer.Serialize(metadata.Unparsed);
        version.MetadataParsed = true;
    }
}
