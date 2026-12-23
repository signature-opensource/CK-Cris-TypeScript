using CK.Cris;

namespace CK.Setup;

/// <summary>
/// The plugin of the configurator for the frontiers of the TypeScript clients: <see cref="TypeScriptClientFrontierAnalyzer"/>.
/// </summary>
public sealed class TypeScriptCrisCKonfPlugin : ICKonfPlugin
{
    /// <inheritdoc />
    public void Register( ICKonfRegistry registry ) => registry.AddAnalyzer<CrisFrontierConfiguration>( new TypeScriptClientFrontierAnalyzer() );
}
