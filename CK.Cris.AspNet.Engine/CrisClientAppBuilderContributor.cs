using CK.Core;
using CK.Setup.Cris;
using System;

[assembly: CK.Setup.AppBuilderContributor( typeof( CK.Setup.CrisClientAppBuilderContributor ) )]

namespace CK.Setup;

/// <summary>
/// Checks the frontiers of the Cris clients when the App builder reads the "ckonf.jsonc" (so the errors show when the
/// configurator saves): a client that has the "Cris" feature has a <c>"Frontier"</c>, valid (<see cref="CrisFrontier"/>), that
/// names "AllExchangeable", "None" or a named frontier of the App (<see cref="CrisAppBuilderContributor.GetFrontiers(AppConfiguration)"/>).
/// <para>
/// The types are checked by the engine (<see cref="CrisClientsAttributeImpl"/>): they need the Poco type system of the App.
/// </para>
/// </summary>
public sealed class CrisClientAppBuilderContributor : IAppBuilderContributor
{
    /// <summary>
    /// The name of the client feature: "Cris".
    /// </summary>
    public const string FeatureName = "Cris";

    /// <summary>
    /// The key of the frontier in the section of the feature: "Frontier".
    /// </summary>
    public const string FrontierKey = "Frontier";

    readonly PartyClientAppBuilderContributor _clients;
    readonly CrisAppBuilderContributor _cris;

    /// <summary>
    /// Initializes a new <see cref="CrisClientAppBuilderContributor"/>.
    /// </summary>
    /// <param name="clients">The contributor of the clients.</param>
    /// <param name="cris">The contributor of the named frontiers.</param>
    public CrisClientAppBuilderContributor( PartyClientAppBuilderContributor clients, CrisAppBuilderContributor cris )
    {
        Throw.CheckNotNullArgument( clients );
        Throw.CheckNotNullArgument( cris );
        _clients = clients;
        _cris = cris;
    }

    /// <summary>
    /// Gets the error of a "Cris" feature without a frontier.
    /// </summary>
    /// <param name="featurePath">The path of the "Cris" section of the client.</param>
    /// <returns>The error message.</returns>
    public static string MissingFrontier( string featurePath )
        => $"\"{featurePath}\" has no \"{FrontierKey}\": there is no implicit frontier (\"{CrisFrontiers.AllExchangeableName}\" lets every public command in, \"{CrisFrontiers.NoneName}\" lets no command in).";

    /// <inheritdoc />
    public bool Contribute( IActivityMonitor monitor, AppBuilderContext context )
    {
        bool success = true;
        foreach( var c in _clients.Clients )
        {
            if( c.Features.TryGetSlot( FeatureName ) is not { } feature || PartyConfigurationCheck.IsFalse( feature ) ) continue;
            var section = feature.TryGetSection( FrontierKey );
            if( section == null )
            {
                monitor.Error( MissingFrontier( feature.Path ) );
                success = false;
                continue;
            }
            var frontier = CrisFrontier.TryParse( monitor, section );
            success &= frontier != null && _cris.GetFrontiers( c.App ).CheckNames( monitor, frontier );
        }
        return success;
    }

    /// <inheritdoc />
    public bool OnContributed( IActivityMonitor monitor, AppBuilderContext context ) => true;
}
