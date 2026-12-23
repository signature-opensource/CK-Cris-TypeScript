using CK.Core;
using System;
using System.Collections.Generic;

namespace CK.Setup;

/// <summary>
/// The narrowing of the frontiers of the clients of an App, a product of the App (see
/// <see cref="CrisClientsAttributeImpl.CreateNarrowing"/>): a technology of the clients removes from the frontier of a
/// client the types that it doesn't handle, with the types that require them (the TypeScript of the commands removes the
/// types that it doesn't generate). An engine action that takes it contributes: the frontiers are compiled once every
/// contributor has been called (<see cref="CrisClientsAttributeImpl.CompileClients"/> takes its <c>Closed&lt;T&gt;</c>).
/// </summary>
public sealed class CrisClientNarrowing
{
    readonly Dictionary<string, HashSet<Type>> _excluded;

    internal CrisClientNarrowing()
    {
        _excluded = new Dictionary<string, HashSet<Type>>( StringComparer.OrdinalIgnoreCase );
    }

    /// <summary>
    /// Removes types from the frontier of a client. A type that is not a Poco type of the App is ignored, as a client that
    /// has no "Cris" feature.
    /// </summary>
    /// <param name="clientName">The name of the client.</param>
    /// <param name="types">The types to remove (with the types that require them).</param>
    public void Exclude( string clientName, IEnumerable<Type> types )
    {
        Throw.CheckNotNullOrWhiteSpaceArgument( clientName );
        Throw.CheckNotNullArgument( types );
        if( !_excluded.TryGetValue( clientName, out var set ) )
        {
            set = new HashSet<Type>();
            _excluded.Add( clientName, set );
        }
        set.UnionWith( types );
    }

    /// <summary>
    /// Gets the types removed from the frontier of a client.
    /// </summary>
    /// <param name="clientName">The name of the client.</param>
    /// <returns>The removed types (empty when none).</returns>
    public IReadOnlyCollection<Type> GetExcluded( string clientName ) => _excluded.TryGetValue( clientName, out var set )
                                                                            ? set
                                                                            : Array.Empty<Type>();
}
