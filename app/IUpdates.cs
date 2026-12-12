using System.Threading.Tasks;

namespace DisPreset;

internal interface IUpdates
{
    Task<ReleaseAsset?> LatestAsync();
    Task InstallAsync(ReleaseAsset asset);
}
