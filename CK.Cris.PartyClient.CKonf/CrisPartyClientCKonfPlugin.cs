using CK.Cris;

namespace CK.Setup;

/// <summary>
/// The plugin of the configurator for the frontiers of the clients: <see cref="CrisClientFrontierAnalyzer"/>.
/// </summary>
public sealed class CrisPartyClientCKonfPlugin : ICKonfPlugin
{
    /// <inheritdoc />
    public void Register( ICKonfRegistry registry ) => registry.AddAnalyzer<CrisFrontierConfiguration>( new CrisClientFrontierAnalyzer() );
}
