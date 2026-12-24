using CK.Core;
using CK.Cris;
using CK.Setup;
using CK.Setup.Cris;
using CK.TypeCache;
using CK.TypeScript;
using NUnit.Framework;
using Shouldly;
using System.Linq;
using static CK.Testing.MonitorTestHelper;

namespace CK.TypeScript.Cris.CKonf.Tests;

public partial interface IPingCommand : ICommand
{
}

[Internal]
public partial interface IAdminCommand : ICommand
{
}

// Its optional field doesn't require the IPingCommand: it stays when the IPingCommand is excluded.
public partial interface IWrapCommand : ICommand
{
    IPingCommand? Inner { get; set; }
}

public partial interface IRegisteredData : IPoco
{
    string Name { get; set; }
}

public partial interface IGetDataCommand : ICommand<IRegisteredData>
{
}

// The client generates the IRegisteredData: its frontier must let it in.
[TypeScriptPackage]
[RegisterTypeScriptType<IRegisteredData>]
public sealed class RegisteringPackage : TypeScriptPackage
{
}

[TestFixture]
public class ClientFrontierTests
{
    const string Asm = "CK.TypeScript.Cris.CKonf.Tests";
    const string NS = "CK.TypeScript.Cris.CKonf.Tests";
    const string ClientPath = "Apps:$App:AppIdentity:Local:PartyClient:Client";
    const string NoTypeScriptPath = "Apps:$App:AppIdentity:Local:PartyClient:NoTypeScript";

    static CKonfHost? _host;
    static ICKonfApp? _app;

    static (CKonfHost Host, ICKonfApp App) GetApp()
    {
        if( _host == null )
        {
            var config = new EngineConfiguration();
            config.FirstBinPath.Path = TestHelper.BinFolder;
            config.FirstBinPath.DiscoverAssembliesFromPath = true;
            var assemblies = AssemblyCache.Run( TestHelper.Monitor, config );
            assemblies.Success.ShouldBeTrue();
            _host = CKonfHost.Create( TestHelper.Monitor, assemblies );
            var engine = new EngineConfiguration();
            engine.FirstBinPath.Path = TestHelper.BinFolder;
            foreach( var t in new[] { typeof( IPingCommand ),
                                      typeof( IAdminCommand ),
                                      typeof( IWrapCommand ),
                                      typeof( IGetDataCommand ),
                                      typeof( IRegisteredData ),
                                      typeof( RegisteringPackage ),
                                      typeof( TypeScriptCrisCommandGenerator ) } )
            {
                engine.FirstBinPath.Types.Add( t );
            }
            // The type set of the client "Client": its TypeScript package.
            var client = new TypeSetConfiguration( "Client" );
            client.Types.Add( typeof( RegisteringPackage ) );
            engine.FirstBinPath.AddTypeSet( client );
            _app = _host.CreateApp( TestHelper.Monitor,
                                    "$App",
                                    Section( "Apps:$App", """
                                        {
                                          "AppIdentity": { "Local": { "PartyClient": {
                                            "Client": { "Cris": {}, "TypeScript": {} },
                                            "NoTypeScript": { "Cris": {} }
                                          } } }
                                        }
                                        """ ),
                                    engine ).ShouldNotBeNull();
        }
        return (_host, _app!);
    }

    // The frontier of a client: its owner is the "Cris" feature of the client.
    static CKonfReport Analyze( string clientPath, string json )
    {
        var (host, app) = GetApp();
        var owner = new CKonfSection( Section( clientPath + ":Cris", "{}" ), typeof( CrisClientConfiguration ), null, app );
        return host.Analyze( TestHelper.Monitor, new CKonfSection( Section( clientPath + ":Cris:Frontier", json ), typeof( CrisFrontierConfiguration ), owner, app ) );
    }

    [Test]
    public void the_plugins_are_discovered()
    {
        var (host, _) = GetApp();
        host.GetAnalyzers( typeof( CrisFrontierConfiguration ) ).Select( a => a.GetType() )
            .ShouldBe( [typeof( CrisFrontierAnalyzer ), typeof( CrisClientFrontierAnalyzer ), typeof( TypeScriptClientFrontierAnalyzer )] );
    }

    [Test]
    public void a_client_refuses_a_named_Internal_command()
    {
        var report = Analyze( NoTypeScriptPath, $$"""{ "Types": [ "{{NS}}.IPingCommand, {{Asm}}", "{{NS}}.IAdminCommand, {{Asm}}" ] }""" );
        var p = report.Problems.ShouldHaveSingleItem();
        p.Path.ShouldBe( NoTypeScriptPath + ":Cris:Frontier:Types:1" );
        p.Level.ShouldBe( LogLevel.Error );
        p.Fix.ShouldBe( CKonfReport.RemoveEntryFix );
        p.Message.ShouldContain( "is [Internal]: a client can't send it" );
        report.Entries.Single( e => e.Path == p.Path ).State.ShouldBe( CKonfEntryState.Refused );
        report.Entries.Single( e => e.Path == NoTypeScriptPath + ":Cris:Frontier:Types:0" ).State.ShouldBe( CKonfEntryState.Known );
    }

    [Test]
    public void an_Internal_command_that_a_glob_brings_leaves_silently()
    {
        var report = Analyze( NoTypeScriptPath, $$"""{ "Types": [ "*, {{Asm}}" ] }""" );
        report.Problems.ShouldBeEmpty();
    }

    [Test]
    public void the_commands_of_a_client_are_its_public_ones()
    {
        var report = Analyze( NoTypeScriptPath, $$"""{ "Types": [ "*, {{Asm}}" ] }""" );
        var commands = Commands( report );
        commands.ShouldContain( c => c.EndsWith( "IPingCommand" ) );
        commands.ShouldContain( c => c.EndsWith( "IGetDataCommand" ) );
        commands.ShouldNotContain( c => c.EndsWith( "IAdminCommand" ) );
        // The same for a TypeScript client.
        Commands( Analyze( ClientPath, $$"""{ "Types": [ "*, {{Asm}}" ] }""" ) ).ShouldBe( commands );
    }

    [Test]
    public void all_the_types_of_a_client_are_listed_and_the_protocol_is_marked()
    {
        var report = Analyze( NoTypeScriptPath, $$"""{ "Types": [ "*, {{Asm}}" ] }""" );
        var types = report.Previews.Where( p => p.Group == CrisFrontierAnalyzer.TypesPreview ).ToList();
        types.Single( p => p.Text == $"{NS}.IPingCommand" ).Detail.ShouldBe( "Command" );
        types.Single( p => p.Text == $"{NS}.IRegisteredData" ).Detail.ShouldBe( "PrimaryPoco" );
        types.Single( p => p.Text == "CK.Cris.ICrisResultError" ).Detail.ShouldBe( "PrimaryPoco (protocol)" );
        types.Single( p => p.Text == "CK.Cris.AmbientValues.IAmbientValuesCollectCommand" ).Detail.ShouldBe( "Command (protocol)" );
        types.ShouldNotContain( p => p.Text == $"{NS}.IAdminCommand" );
    }

    [Test]
    public void an_excluded_command_that_a_kept_one_references_stays_excluded()
    {
        var report = Analyze( NoTypeScriptPath, $$"""{ "Types": [ "*, {{Asm}}" ], "ExcludedTypes": [ "{{NS}}.IPingCommand, {{Asm}}" ] }""" );
        report.Problems.ShouldBeEmpty();
        var commands = Commands( report );
        commands.ShouldContain( c => c.EndsWith( "IWrapCommand" ) );
        commands.ShouldNotContain( c => c.EndsWith( "IPingCommand" ) );
    }

    [Test]
    public void a_frontier_that_is_not_the_one_of_a_client_is_not_analyzed_by_the_clients_plugins()
    {
        var (host, app) = GetApp();
        var report = host.Analyze( TestHelper.Monitor,
                                   new CKonfSection( Section( "Apps:$App:F", $$"""{ "Types": [ "{{NS}}.IAdminCommand, {{Asm}}" ] }""" ),
                                                     typeof( CrisFrontierConfiguration ),
                                                     null,
                                                     app ) );
        report.Problems.ShouldBeEmpty();
        report.Previews.ShouldNotContain( p => p.Group == TypeScriptClientFrontierAnalyzer.NeededPreview );
        // Not a client's frontier: its commands are all the ones that it lets through.
        Commands( report ).ShouldContain( c => c.EndsWith( "IAdminCommand" ) );
    }

    [Test]
    public void a_Poco_that_a_package_of_the_client_registers_must_be_in_its_frontier()
    {
        var report = Analyze( ClientPath, $$"""{ "Types": [ "{{NS}}.IPingCommand, {{Asm}}" ] }""" );
        var p = report.Problems.ShouldHaveSingleItem();
        p.Path.ShouldBe( ClientPath + ":Cris:Frontier:Types" );
        p.Level.ShouldBe( LogLevel.Error );
        p.Fix.ShouldBe( CKonfReport.AddEntryFix );
        p.FixArgument.ShouldBe( $"{NS}.IRegisteredData, {Asm}" );
        p.Message.ShouldContain( $"is registered by the package '{NS}.RegisteringPackage' of the client 'Client' but it is not in its frontier: add it (or \"*, {Asm}\")." );
        var needed = report.Previews.Where( p => p.Group == TypeScriptClientFrontierAnalyzer.NeededPreview ).ShouldHaveSingleItem();
        needed.Text.ShouldContain( "IRegisteredData" );
        needed.Fix.ShouldBe( CKonfReport.AddEntryFix );
        needed.FixArgument.ShouldBe( $"{NS}.IRegisteredData, {Asm}" );
    }

    [Test]
    public void a_Poco_that_a_named_command_reaches_is_in_the_frontier()
    {
        var report = Analyze( ClientPath, $$"""{ "Types": [ "{{NS}}.IGetDataCommand, {{Asm}}" ] }""" );
        report.Problems.ShouldBeEmpty();
        report.Previews.ShouldNotContain( p => p.Group == TypeScriptClientFrontierAnalyzer.NeededPreview );
    }

    [Test]
    public void a_Poco_that_a_package_of_the_client_registers_can_t_be_excluded()
    {
        var report = Analyze( ClientPath, $$"""{ "Types": [ "*, {{Asm}}" ], "ExcludedTypes": [ "{{NS}}.IRegisteredData, {{Asm}}" ] }""" );
        var p = report.Problems.ShouldHaveSingleItem();
        p.Path.ShouldBe( ClientPath + ":Cris:Frontier:ExcludedTypes:0" );
        p.Level.ShouldBe( LogLevel.Error );
        p.Fix.ShouldBe( CKonfReport.RemoveEntryFix );
        p.Message.ShouldContain( $"but it is excluded by its frontier: remove the exclusion, or exclude '{NS}.RegisteringPackage' from the client." );
    }

    [Test]
    public void a_client_without_TypeScript_has_no_package()
    {
        var report = Analyze( NoTypeScriptPath, $$"""{ "Types": [ "{{NS}}.IPingCommand, {{Asm}}" ] }""" );
        report.Problems.ShouldBeEmpty();
    }

    static string[] Commands( CKonfReport report ) => report.Previews.Where( p => p.Group == CrisFrontierAnalyzer.CommandsPreview ).Select( p => p.Text ).ToArray();

    static ImmutableConfigurationSection Section( string path, string json )
    {
        var m = new MutableConfigurationSection( path );
        m.AddJson( json );
        return new ImmutableConfigurationSection( m );
    }
}
