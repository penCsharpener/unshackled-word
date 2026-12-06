namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>Operation names of the seed jobs of the German Strong's texts (roadmap 0036; <c>GET api/maintainer/seed/status</c> shows them).</summary>
public static class StrongsGermanSeedJobs
{
    public const string ExportOperation = "strongsGermanSeedExport";
    public const string ImportOperation = "strongsGermanSeedImport";
}
