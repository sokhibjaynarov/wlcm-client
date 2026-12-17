using Wlcm.Partner;

namespace Wlcm;

/// <summary>Entry point to the WLCM partner API.</summary>
public interface IWlcmClient
{
    /// <summary>The calling partner's own profile.</summary>
    IWlcmPartner Partner { get; }
}
