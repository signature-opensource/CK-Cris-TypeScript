using CK.Core;
using CK.Cris;
using CK.Setup.Cris;
using CK.TypeCache;
using CK.TypeScript;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CK.Setup;

/// <summary>
/// Analyzes the frontier of a TypeScript client (a <see cref="CrisFrontierConfiguration"/> whose owner is a
/// <see cref="CrisClientConfiguration"/>, in an App that has the TypeScript of the commands) after the analyzer of the
/// clients (<see cref="CrisClientFrontierAnalyzer"/>): the Poco types that the selected TypeScript packages of the client
/// register (<c>[RegisterTypeScriptType&lt;T&gt;]</c>) must be in its frontier, as the build checks it
/// (<see cref="TypeScriptInitializer.RestrictPocoTypes"/>).
/// <list type="bullet">
///   <item>A type outside the frontier is an error on its <c>"Types"</c>, with the fix "AddEntry" (the type itself: the
///   least widening).</item>
///   <item>A type that an entry of its <c>"ExcludedTypes"</c> names (the type or its assembly) is an error on this entry,
///   with the fix "RemoveEntry" (or exclude the package from the client: the user's choice).</item>
///   <item>The preview "Needed by its packages" lists them, with the same fixes.</item>
///   <item>The preview "Commands" becomes the commands of the client without the types that its TypeScript doesn't
///   generate (<see cref="TypeScriptInitializer.NotGeneratedTypes"/>).</item>
/// </list>
/// </summary>
public sealed class TypeScriptClientFrontierAnalyzer : ICKonfSectionAnalyzer
{
    /// <summary>
    /// The name of the preview group of the Poco types that the packages of the client register outside its frontier.
    /// </summary>
    public const string NeededPreview = "Needed by its packages";

    /// <inheritdoc />
    public void Analyze( IActivityMonitor monitor, CKonfSection section, CKonfReport report )
    {
        var client = CrisClientFrontierSection.TryCreate( monitor, section );
        if( client == null ) return;
        var app = section.App;
        // The App has the TypeScript of the commands and the client is a TypeScript client.
        if( app.TypeCache.Find( typeof( TypeScriptCrisCommandGenerator ) ) is not { } generator || !app.Types.Contains( generator ) ) return;
        if( client.Client.TryGetSection( TypeScriptAppBuilderContributor.FeatureName ) is not { } ts || PartyConfigurationCheck.IsFalse( ts ) ) return;
        var clientSet = app.BinPath.FindTypeSet( client.ClientName );
        if( clientSet == null || !app.TypeSets.TryGetValue( clientSet.Name, out var members ) )
        {
            report.AddProblem( section.Path, LogLevel.Warn, $"The type set of the client '{client.ClientName}' is not computed: what its TypeScript packages register is not checked." );
            return;
        }
        TypeScriptPackageSelection.Target? selection;
        using( monitor.CollectEntries( out var errors ) )
        {
            selection = TypeScriptInitializer.SelectClientPackages( monitor, app.TypeCache, app.Types, client.ClientName, clientSet, members );
            if( selection == null )
            {
                report.AddProblem( section.Path, LogLevel.Warn, $"The TypeScript packages of the client '{client.ClientName}' can't be selected: what they register is not checked. {errors.Select( e => e.Text ).Concatenate( " " )}" );
                return;
            }
        }
        var set = client.GetClientSet( TypeScriptInitializer.NotGeneratedTypes );
        // The commands of the client without the types that its TypeScript doesn't generate (and the commands that require them).
        report.RemovePreviews( CrisFrontierAnalyzer.CommandsPreview );
        CrisFrontierAnalyzer.AddCommandsPreview( report, set );
        var typeSystem = set.TypeSystem;
        // The Poco types registered outside the frontier, with the packages that register them.
        var missing = new Dictionary<IPocoType, List<Type>>();
        foreach( var package in selection.Packages )
        {
            foreach( var registered in GetRegisteredTypes( app.TypeCache.Get( package.DecoratedType ) ) )
            {
                if( typeSystem.FindByType( registered ) is not { } p
                    || !typeSystem.SetManager.AllExchangeable.Contains( p )
                    || set.Contains( p ) )
                {
                    continue;
                }
                var poco = p.NonNullable;
                if( !missing.TryGetValue( poco, out var packages ) ) missing.Add( poco, packages = new List<Type>() );
                if( !packages.Contains( package.DecoratedType ) ) packages.Add( package.DecoratedType );
            }
        }
        var typesPath = section.Path + ":Types";
        foreach( var (poco, packages) in missing.OrderBy( m => m.Key.CSharpName, StringComparer.Ordinal ) )
        {
            var entry = $"{poco.Type.FullName}, {poco.Type.Assembly.GetName().Name}";
            var by = packages.Count == 1
                        ? $"the package '{packages[0].ToCSharpName()}'"
                        : $"the packages '{packages.Select( p => p.ToCSharpName() ).Concatenate( "', '" )}'";
            var exclusion = client.Frontier.ExcludedTypes.FirstOrDefault( e => Names( client.Compiler, e, poco ) );
            if( exclusion != null )
            {
                var path = client.Paths[exclusion];
                report.AddProblem( path,
                                   LogLevel.Error,
                                   $"'{poco.CSharpName}' is registered by {by} of the client '{client.ClientName}' but it is excluded by its frontier: remove the exclusion, or exclude '{packages.Select( p => p.ToCSharpName() ).Concatenate( "', '" )}' from the client.",
                                   CKonfReport.RemoveEntryFix );
                report.AddPreview( NeededPreview, poco.CSharpName, $"Registered by {by}, excluded by '{exclusion.Text}'.", path, CKonfReport.RemoveEntryFix );
            }
            else
            {
                report.AddProblem( typesPath,
                                   LogLevel.Error,
                                   $"'{poco.CSharpName}' is registered by {by} of the client '{client.ClientName}' but it is not in its frontier: add it (or \"*, {poco.Type.Assembly.GetName().Name}\").",
                                   CKonfReport.AddEntryFix,
                                   entry );
                report.AddPreview( NeededPreview, poco.CSharpName, $"Registered by {by}.", typesPath, CKonfReport.AddEntryFix, entry );
            }
        }
    }

    // The T of the [RegisterTypeScriptType<T>] of a package.
    static IEnumerable<Type> GetRegisteredTypes( ICachedType package )
    {
        foreach( var a in package.RawAttributes )
        {
            var aType = a.GetType();
            if( aType.IsGenericType && aType.GetGenericTypeDefinition() == typeof( RegisterTypeScriptTypeAttribute<> ) )
            {
                yield return aType.GetGenericArguments()[0];
            }
        }
    }

    // An exclusion names a type: the type itself or the glob of its assembly.
    static bool Names( CrisFrontierCompiler compiler, CrisFrontierEntry e, IPocoType poco )
    {
        return e.Kind switch
        {
            CrisFrontierEntryKind.Type => compiler.FindType( e )?.NonNullable == poco,
            CrisFrontierEntryKind.Glob => string.Equals( e.AssemblyName, poco.Type.Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase ),
            _ => false
        };
    }
}
