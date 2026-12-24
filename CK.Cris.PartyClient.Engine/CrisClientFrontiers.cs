using CK.Core;
using CK.Cris;
using CK.Cris.AmbientValues;
using CK.Setup.Cris;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace CK.Setup;

/// <summary>
/// The compiled frontier of a client (see <see cref="CrisClientsAttributeImpl"/>).
/// </summary>
/// <param name="Name">The name of the client.</param>
/// <param name="Frontier">The frontier as it is written in the configuration.</param>
/// <param name="FilterName">The name of the run time filter of the client: "Client:{Name}".</param>
/// <param name="TypeSet">The type set of the client: the public commands of its frontier, the protocol, the types that come with them.</param>
/// <param name="Commands">The names of the commands that the client can send.</param>
public sealed record CrisClientFrontier( string Name, string Frontier, string FilterName, IPocoTypeSet TypeSet, IReadOnlyList<string> Commands );

/// <summary>
/// The compiled frontiers of the clients of an App, by client name (see <see cref="CrisClientsAttributeImpl"/>), a product of
/// the App: a technology of the clients (like the TypeScript of the commands) takes the frontier of its client.
/// </summary>
public sealed class CrisClientFrontiers
{
    /// <summary>
    /// The name of the section of the description of the App: "CrisClients".
    /// </summary>
    public const string DescriptionSection = "CrisClients";

    /// <summary>
    /// The protocol of a client, in the type set of every client: the call result, its error, the ambient values and their
    /// collect command, and the level of a user message (the messages of a result and of its error carry it; it is a Poco
    /// type of the App only when a package registers it).
    /// </summary>
    public static IReadOnlyList<Type> ProtocolTypes { get; } = new[] { typeof( ICrisCallResult ), typeof( ICrisResultError ), typeof( IAmbientValues ), typeof( IAmbientValuesCollectCommand ), typeof( CK.Core.UserMessageLevel ) };

    /// <summary>
    /// Gets the type set of a client from the type set of its frontier: what a client sends and receives, the public
    /// commands only (the other ones leave with the types that require them), the protocol of a client
    /// (<see cref="ProtocolTypes"/>), without the types that a technology of the client doesn't handle.
    /// </summary>
    /// <param name="frontier">The compiled frontier of the client (<see cref="CrisFrontierCompiler"/>).</param>
    /// <param name="narrowing">The types that a technology of the client doesn't handle (<see cref="CrisClientNarrowing"/>).</param>
    /// <returns>The type set of the client.</returns>
    public static IPocoTypeSet GetClientSet( IPocoTypeSet frontier, IEnumerable<IPocoType> narrowing )
    {
        Throw.CheckNotNullArgument( frontier );
        Throw.CheckNotNullArgument( narrowing );
        var typeSystem = frontier.TypeSystem;
        var protocol = ProtocolTypes.Select( typeSystem.FindByType ).OfType<IPocoType>();
        var notPublic = typeSystem.AllNonNullableTypes.OfType<IPrimaryPocoType>()
                                                      .Where( p => CrisType.IsCommand( p ) && CrisType.GetExposure( p ) != CrisExposure.Public );
        // From the frontier itself: including its types in an empty set would visit their fields again and bring back the
        // excluded types that the kept ones reference without requiring them (a nullable field).
        return frontier.IncludeAndExclude( protocol, notPublic.Concat( narrowing ) );
    }

    /// <summary>
    /// Gets the <c>[Internal]</c> commands that a frontier names (its <see cref="CrisFrontierEntryKind.Type"/> entries): a
    /// client never sends them (a transport of the commands refuses them), they are errors (see <see cref="InternalCommandMessage"/>).
    /// The compiler refuses the <c>[Private]</c> ones. The commands that come through a glob or a name leave silently.
    /// </summary>
    /// <param name="compiler">The compiler of the frontiers of the App.</param>
    /// <param name="frontier">The frontier of a client.</param>
    /// <returns>The entries that name an <c>[Internal]</c> command.</returns>
    public static IEnumerable<CrisFrontierEntry> GetInternalCommands( CrisFrontierCompiler compiler, CrisFrontier frontier )
    {
        Throw.CheckNotNullArgument( compiler );
        Throw.CheckNotNullArgument( frontier );
        foreach( var e in frontier.Types )
        {
            if( e.Kind != CrisFrontierEntryKind.Type ) continue;
            var primary = compiler.FindType( e ) switch { IPrimaryPocoType p => p, ISecondaryPocoType s => s.PrimaryPocoType, _ => null };
            if( primary != null && CrisType.IsCommand( primary ) && CrisType.GetExposure( primary ) == CrisExposure.Internal )
            {
                yield return e;
            }
        }
    }

    /// <summary>
    /// Gets the error of an <c>[Internal]</c> command that the frontier of a client names (see <see cref="GetInternalCommands"/>).
    /// </summary>
    /// <param name="frontierPath">The path of the frontier.</param>
    /// <param name="entry">The entry that names the command.</param>
    /// <returns>The message.</returns>
    public static string InternalCommandMessage( string frontierPath, CrisFrontierEntry entry ) => $"'{frontierPath}': '{entry.Text}' is [Internal]: a client can't send it (a client sends the public commands only).";

    readonly IReadOnlyDictionary<string, CrisClientFrontier> _clients;

    internal CrisClientFrontiers( IReadOnlyDictionary<string, CrisClientFrontier> clients )
    {
        _clients = clients;
    }

    /// <summary>
    /// Gets the compiled frontiers by client name (case insensitive): the clients that have the "Cris" feature.
    /// </summary>
    public IReadOnlyDictionary<string, CrisClientFrontier> Clients => _clients;

    /// <summary>
    /// Gets the compiled frontier of a client.
    /// </summary>
    /// <param name="name">The name of the client.</param>
    /// <returns>The frontier, null when the client has no "Cris" feature.</returns>
    public CrisClientFrontier? Find( string name ) => _clients.GetValueOrDefault( name );

    /// <summary>
    /// Gets the "CrisClients" section of the description of the App: the clients (their name, their frontier as it is
    /// written, their filter name and the commands that they can send).
    /// </summary>
    /// <returns>The section.</returns>
    public JsonObject ToJson()
    {
        var clients = new JsonArray();
        foreach( var c in _clients.Values.OrderBy( c => c.Name, StringComparer.Ordinal ) )
        {
            clients.Add( new JsonObject
            {
                ["Name"] = c.Name,
                ["Frontier"] = c.Frontier,
                ["Filter"] = c.FilterName,
                ["Commands"] = new JsonArray( c.Commands.Select( n => (JsonNode)n ).ToArray() )
            } );
        }
        return new JsonObject { ["Clients"] = clients };
    }

    /// <summary>
    /// Gets the markdown of the "CrisClients" section: the table of the clients.
    /// </summary>
    /// <returns>The markdown.</returns>
    public string ToMarkdown()
    {
        var nl = Environment.NewLine;
        var b = new StringBuilder();
        b.Append( "| Client | Frontier | Filter | Commands |" ).Append( nl )
         .Append( "|---|---|---|---|" ).Append( nl );
        foreach( var c in _clients.Values.OrderBy( c => c.Name, StringComparer.Ordinal ) )
        {
            var commands = c.Commands.Count == 0 ? "*(none)*" : string.Join( ", ", c.Commands.Select( n => $"`{n}`" ) );
            b.Append( "| `" ).Append( c.Name ).Append( "` | `" ).Append( c.Frontier.Replace( "|", "\\|" ) ).Append( "` | `" )
             .Append( c.FilterName ).Append( "` | " ).Append( commands ).Append( " |" ).Append( nl );
        }
        return b.ToString();
    }
}
