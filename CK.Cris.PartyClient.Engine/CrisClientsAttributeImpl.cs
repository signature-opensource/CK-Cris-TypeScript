using CK.AppIdentity;
using CK.Core;
using CK.Cris;
using CK.Engine.ReaDI;
using CK.Setup.Cris;
using CK.TypeCache;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CK.Setup;

/// <summary>
/// The engine of the Cris clients (through the <see cref="CrisClientsAttribute"/> of <see cref="CrisClientFeatureDriver"/>),
/// in every App that has the "Cris" client feature: the frontier of each client (see <see cref="CrisClientConfiguration.Frontier"/>)
/// is compiled with the types of the App (see <see cref="CrisClientFrontiers"/>).
/// <list type="bullet">
///   <item>The type set of a client is the type set of its frontier (<see cref="CrisFrontierCompiler"/>) restricted to what a
///   client sends and receives: the public commands only (an <c>[Internal]</c> command named by the frontier is an error, the
///   other ones that a name or a glob brings leave silently, with the types that require them), the protocol of a client
///   (<see cref="CrisClientFrontiers.ProtocolTypes"/>), without the types that a technology of the client doesn't handle
///   (<see cref="CrisClientNarrowing"/>).</item>
///   <item>It is the run time filter "Client:{Name}" of the serialization (<see cref="CrisClientFeature.FilterName"/>): the
///   frontier is burnt absent (<see cref="CompiledConfigurationBuilder.Replace"/>), the run time derives the name of the
///   filter from the name of the client.</item>
///   <item>The technologies of the client take it (<see cref="CrisClientFrontiers"/>, a product of the App).</item>
///   <item>The clients, their frontier, their filter and their commands are the <c>"CrisClients"</c> section of the description
///   of the App (<see cref="AppDescription"/>).</item>
/// </list>
/// </summary>
[ReaDI]
public sealed class CrisClientsAttributeImpl : EngineAttributeImpl<ICachedType, CrisClientsAttribute>
{
    /// <summary>
    /// Creates the narrowing of the frontiers of the clients of the App, that the technologies of the clients complete.
    /// </summary>
    /// <param name="app">The App.</param>
    /// <returns>The narrowing.</returns>
    [ReaDI]
    public CrisClientNarrowing CreateNarrowing( AppGenContext app ) => new CrisClientNarrowing();

    /// <summary>
    /// Compiles the frontiers of the clients of the party of the App once their narrowing is closed, registers their filters,
    /// burns the frontiers absent and describes them.
    /// </summary>
    /// <param name="monitor">The monitor to use.</param>
    /// <param name="app">The App.</param>
    /// <param name="directory">The Cris types of the App.</param>
    /// <param name="layer">The serialization layer of the App: it receives the filters.</param>
    /// <param name="compiled">The burnt values of the App.</param>
    /// <param name="description">The description of the App.</param>
    /// <param name="narrowing">The closed narrowing of the frontiers.</param>
    /// <param name="check">The check of the party of the App. Null when the App has no party components.</param>
    /// <param name="compiler">The compiler of the frontiers. Null when the named frontiers are invalid (the error is logged).</param>
    /// <returns>The frontiers of the clients, null on error.</returns>
    [ReaDI]
    public CrisClientFrontiers? CompileClients( IActivityMonitor monitor,
                                                AppGenContext app,
                                                ICrisDirectoryServiceEngine directory,
                                                PocoSerializationLayer layer,
                                                CompiledConfigurationBuilder compiled,
                                                AppDescription description,
                                                Closed<CrisClientNarrowing> narrowing,
                                                PartyConfigurationCheck? check = null,
                                                CrisFrontierCompiler? compiler = null )
    {
        var result = new Dictionary<string, CrisClientFrontier>( StringComparer.OrdinalIgnoreCase );
        if( app.IsUnifiedPure || check == null || app.Configuration == null || check.Parties.Count == 0 ) return new CrisClientFrontiers( result );
        // The clients are declared by the root party (the instances of a fleet App share the clients of their template).
        if( !PartyClientAppBuilderContributor.TryReadClients( monitor, check.Parties[0].Resolution.Local.Anchor, out var clients ) ) return null;
        if( clients == null ) return new CrisClientFrontiers( result );
        var declared = clients.Clients.Where( c => c.Value.Features.TryGetSlot( CrisClientAppBuilderContributor.FeatureName ) is { } s && !PartyConfigurationCheck.IsFalse( s ) )
                                      .ToList();
        if( declared.Count == 0 ) return new CrisClientFrontiers( result );
        if( compiler == null ) return null;
        using( monitor.OpenInfo( $"Compiling the frontiers of the Cris clients of {app}." ) )
        {
            var typeSystem = compiler.TypeSystem;
            var protocol = CrisClientFrontiers.ProtocolTypes.Select( t => typeSystem.FindByType( t ) ).OfType<IPocoType>().ToArray();
            var notPublic = directory.CrisTypes.Where( t => IsCommand( t ) && t.Exposure != CrisExposure.Public )
                                               .Select( t => (IPocoType)t.CrisPocoType )
                                               .ToArray();
            var appPath = app.Configuration.Path;
            bool success = true;
            foreach( var (name, client) in declared )
            {
                var feature = client.Features[CrisClientAppBuilderContributor.FeatureName];
                var section = feature.TryGetSection( CrisClientAppBuilderContributor.FrontierKey );
                if( section == null )
                {
                    monitor.Error( CrisClientAppBuilderContributor.MissingFrontier( feature.Path ) );
                    success = false;
                    continue;
                }
                var frontier = CrisFrontier.TryRead( monitor, section );
                var set = frontier != null ? compiler.TryCompile( monitor, frontier ) : null;
                if( frontier == null || set == null || !CheckNamedCommands( monitor, directory, frontier ) )
                {
                    success = false;
                    continue;
                }
                var excluded = notPublic.Concat( narrowing.Value.GetExcluded( name ).Select( t => typeSystem.FindByType( t ) ).OfType<IPocoType>() );
                set = typeSystem.SetManager.EmptyExchangeable.IncludeAndExclude( set.NonNullableTypes.Concat( protocol ), excluded );
                var filterName = CrisClientFeature.FilterPrefix + name;
                if( !layer.RegisterExchangeableRuntimeFilter( monitor, filterName, set )
                    || !compiled.Replace( monitor, section.Path[(appPath.Length + 1)..], null ) )
                {
                    success = false;
                    continue;
                }
                if( frontier.Name is string n
                    && n.Equals( CrisFrontiers.AllExchangeableName, StringComparison.OrdinalIgnoreCase )
                    && client.Features.TryGetSlot( "Hosting" ) is { } hosting
                    && !PartyConfigurationCheck.IsFalse( hosting ) )
                {
                    monitor.Warn( $"'{section.Path}' is \"{CrisFrontiers.AllExchangeableName}\": the client '{name}' is served by its party and every public command of the App is in its frontier. Name the commands that it sends (their assembly with \"*, Assembly\")." );
                }
                var commands = directory.CrisTypes.Where( t => IsCommand( t ) && set.Contains( t.CrisPocoType ) )
                                                  .Select( t => t.PocoName )
                                                  .Order( StringComparer.Ordinal )
                                                  .ToList();
                result.Add( name, new CrisClientFrontier( name, frontier.ToString(), filterName, set, commands ) );
            }
            if( !success ) return null;
            var frontiers = new CrisClientFrontiers( result );
            if( result.Count > 0 ) description.Add( monitor, CrisClientFrontiers.DescriptionSection, frontiers.ToJson(), "The Cris clients", frontiers.ToMarkdown() );
            return frontiers;
        }
    }

    static bool IsCommand( CrisType t ) => t.Kind is CrisPocoKind.Command or CrisPocoKind.CommandWithResult;

    // A command named by the frontier of a client must be public: a client never sends an [Internal] one (a transport of the
    // commands refuses it). The compiler refuses the [Private] ones. The commands that come through a glob or a name leave silently.
    static bool CheckNamedCommands( IActivityMonitor monitor, ICrisDirectoryServiceEngine directory, CrisFrontier frontier )
    {
        bool success = true;
        foreach( var e in frontier.Types )
        {
            if( e.Kind != CrisFrontierEntryKind.Type || FindCrisType( directory, e ) is not CrisType t || !IsCommand( t ) ) continue;
            if( t.Exposure == CrisExposure.Internal )
            {
                monitor.Error( $"'{frontier.Path}': '{e.Text}' is [Internal]: a client can't send it (a client sends the public commands only)." );
                success = false;
            }
        }
        return success;
    }

    static CrisType? FindCrisType( ICrisDirectoryServiceEngine directory, CrisFrontierEntry e )
    {
        var typeName = e.TypeName!.Replace( '+', '.' );
        foreach( var t in directory.CrisTypes )
        {
            var p = t.CrisPocoType;
            if( p.SecondaryTypes.Select( s => s.Type ).Prepend( p.Type ).Any( i => typeName.Equals( i.FullName?.Replace( '+', '.' ), StringComparison.Ordinal )
                                                                                   && e.AssemblyName!.Equals( i.Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase ) ) )
            {
                return t;
            }
        }
        return null;
    }
}
