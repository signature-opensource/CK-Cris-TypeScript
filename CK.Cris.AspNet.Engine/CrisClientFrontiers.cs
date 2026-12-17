using CK.Cris;
using CK.Cris.AmbientValues;
using CK.Cris.AspNet;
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
/// The compiled frontiers of the clients of an App, by client name (see <see cref="CrisClientsAttributeImpl"/>): the TypeScript
/// of the commands (<see cref="TypeScriptCrisCommandGenerator"/>) takes the frontier of its client.
/// </summary>
public sealed class CrisClientFrontiers
{
    /// <summary>
    /// The name of the section of the description of the App: "CrisClients".
    /// </summary>
    public const string DescriptionSection = "CrisClients";

    /// <summary>
    /// The protocol of "/.cris", in the type set of every client: the call result, its error, the ambient values and their
    /// collect command, and the level of a user message (the TypeScript of the protocol uses it: <c>SimpleUserMessage</c>,
    /// <c>CrisResultError</c>, <c>HttpCrisEndpoint</c>; it is a Poco type of the App only when a package registers it).
    /// </summary>
    public static IReadOnlyList<Type> ProtocolTypes { get; } = new[] { typeof( ICrisCallResult ), typeof( ICrisResultError ), typeof( IAmbientValues ), typeof( IAmbientValuesCollectCommand ), typeof( CK.Core.UserMessageLevel ) };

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
