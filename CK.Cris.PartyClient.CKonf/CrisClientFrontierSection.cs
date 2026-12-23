using CK.Core;
using CK.Cris;
using CK.Setup.Cris;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CK.Setup;

/// <summary>
/// The frontier of a client (a <see cref="CrisFrontierConfiguration"/> whose owner is a <see cref="CrisClientConfiguration"/>),
/// read and compiled as the build does, for the analyzers of the frontiers of the clients. The problems of the frontier
/// itself are the ones of the analyzer of CK.Cris.CKonf (<see cref="CrisFrontierAnalyzer"/>, that runs first): an invalid
/// frontier has no <see cref="CrisClientFrontierSection"/>.
/// </summary>
public sealed class CrisClientFrontierSection
{
    readonly CKonfSection _section;

    CrisClientFrontierSection( CKonfSection section,
                               string clientName,
                               ImmutableConfigurationSection client,
                               CrisFrontier frontier,
                               IReadOnlyDictionary<CrisFrontierEntry, string> paths,
                               CrisFrontierCompiler compiler,
                               IPocoTypeSet frontierSet )
    {
        _section = section;
        ClientName = clientName;
        Client = client;
        Frontier = frontier;
        Paths = paths;
        Compiler = compiler;
        FrontierSet = frontierSet;
    }

    /// <summary>
    /// Gets the analyzed section.
    /// </summary>
    public CKonfSection Section => _section;

    /// <summary>
    /// Gets the name of the client.
    /// </summary>
    public string ClientName { get; }

    /// <summary>
    /// Gets the section of the client (its features are its keys).
    /// </summary>
    public ImmutableConfigurationSection Client { get; }

    /// <summary>
    /// Gets the frontier.
    /// </summary>
    public CrisFrontier Frontier { get; }

    /// <summary>
    /// Gets the path of each entry of the frontier ("...:Types:0").
    /// </summary>
    public IReadOnlyDictionary<CrisFrontierEntry, string> Paths { get; }

    /// <summary>
    /// Gets the compiler of the frontiers of the App.
    /// </summary>
    public CrisFrontierCompiler Compiler { get; }

    /// <summary>
    /// Gets the compiled frontier (<see cref="CrisFrontierCompiler.TryCompile(IActivityMonitor, CrisFrontier)"/>), before the
    /// rule of the clients.
    /// </summary>
    public IPocoTypeSet FrontierSet { get; }

    /// <summary>
    /// Gets the type set of the client, as the build compiles it (<see cref="CrisClientFrontiers.GetClientSet"/>).
    /// </summary>
    /// <param name="narrowing">The types that the technologies of the client don't handle.</param>
    /// <returns>The type set of the client.</returns>
    public IPocoTypeSet GetClientSet( IEnumerable<Type> narrowing )
    {
        Throw.CheckNotNullArgument( narrowing );
        return CrisClientFrontiers.GetClientSet( FrontierSet, narrowing.Select( FrontierSet.TypeSystem.FindByType ).OfType<IPocoType>() );
    }

    /// <summary>
    /// Reads and compiles the frontier of a client.
    /// </summary>
    /// <param name="monitor">The monitor to use.</param>
    /// <param name="section">The section of a frontier.</param>
    /// <returns>The frontier of the client, null when the section is not the frontier of a client or when it is invalid.</returns>
    public static CrisClientFrontierSection? TryCreate( IActivityMonitor monitor, CKonfSection section )
    {
        Throw.CheckNotNullArgument( monitor );
        Throw.CheckNotNullArgument( section );
        if( section.Owner is not { } owner || owner.Model != typeof( CrisClientConfiguration ) ) return null;
        // The owner is the "Cris" feature of the client: the client is its parent.
        var appPath = section.App.Configuration.Path;
        var ownerPath = owner.Path;
        int lastColon = ownerPath.LastIndexOf( ':' );
        if( lastColon <= appPath.Length || !ownerPath.StartsWith( appPath + ":", StringComparison.OrdinalIgnoreCase ) ) return null;
        var clientPath = ownerPath[..lastColon];
        var client = section.App.Configuration.TryGetSection( clientPath[(appPath.Length + 1)..] );
        if( client == null ) return null;
        var context = CrisFrontierContext.Get( monitor, section.App );
        if( context.Compiler == null ) return null;
        // The problems of the frontier are the ones of the analyzer of CK.Cris.CKonf: they are not logged here.
        using( monitor.CollectEntries( out var _ ) )
        {
            var frontier = CrisFrontier.TryRead( monitor, section.Value );
            if( frontier == null ) return null;
            var paths = new Dictionary<CrisFrontierEntry, string>( ReferenceEqualityComparer.Instance );
            if( !MapPaths( section.Value, "Types", frontier.Types, paths )
                || !MapPaths( section.Value, "ExcludedTypes", frontier.ExcludedTypes, paths ) )
            {
                return null;
            }
            var set = context.Compiler.TryCompile( monitor, frontier, ( e, level, message ) => { } );
            if( set == null ) return null;
            return new CrisClientFrontierSection( section, client.Key, client, frontier, paths, context.Compiler, set );
        }
    }

    // The entries of a list are its children in the order of their index ("Types:0", "Types:1"...).
    static bool MapPaths( ImmutableConfigurationSection frontier, string key, IReadOnlyList<CrisFrontierEntry> entries, Dictionary<CrisFrontierEntry, string> paths )
    {
        var children = frontier.TryGetSection( key )?.GetChildren()
                                                      .Select( c => (c.Path, Index: int.TryParse( c.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var i ) ? i : -1) )
                                                      .Where( x => x.Index >= 0 )
                                                      .OrderBy( x => x.Index )
                                                      .Select( x => x.Path )
                                                      .ToList()
                       ?? [];
        if( children.Count != entries.Count ) return false;
        for( int i = 0; i < entries.Count; i++ ) paths.Add( entries[i], children[i] );
        return true;
    }
}
