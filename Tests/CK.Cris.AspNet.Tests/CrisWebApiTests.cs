#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member

using CK.Core;
using CK.Cris.WebApi;
using CK.Testing;
using CK.TypeScript;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shouldly;
using System.Net;
using System.Threading.Tasks;
using static CK.Testing.MonitorTestHelper;

namespace CK.Cris.AspNet.Tests;

/// <summary>
/// A command mapped on an API route (CK.Cris.WebApi) is posted alone ("{}" for a command without property) to a path
/// that is outside "/.cris".
/// </summary>
[TestFixture]
public partial class CrisWebApiTests
{
    public partial interface ICommandRoutedPart : ICommandPart
    {
    }

    public partial interface IPlainApiCommand : ICommand
    {
    }

    public partial interface IRoutedApiCommand : ICommand, ICommandRoutedPart
    {
    }

    [Internal]
    public partial interface IInternalApiCommand : ICommand
    {
    }

    public partial interface IMockCommand : ICommand<string>
    {
        string DeviceName { get; set; }

        int Count { get; set; }
    }

    public class Handlers : IAutoService
    {
        public static int Called;

        [CommandHandler]
        public void Handle( IPlainApiCommand cmd ) => Called++;

        [CommandHandler]
        public void Handle( IRoutedApiCommand cmd ) => Called++;

        [CommandHandler]
        public void Handle( IInternalApiCommand cmd ) => Called++;

        [CommandHandler]
        public string Handle( IMockCommand cmd ) => $"{cmd.DeviceName}:{cmd.Count}";
    }

    [TypeScriptPackage]
    [CrisRoute<ICommandRoutedPart>( "/.cris/routed" )]
    public class RoutedPackage : TypeScriptPackage
    {
    }

    [Test]
    public async Task a_command_of_the_default_route_executes_on_its_api_route_Async()
    {
        await using var runningServer = await CreateServerAsync();
        Handlers.Called = 0;
        var r = await runningServer.Client.PostJsonAsync( "/api/plain", "{}" );
        r.StatusCode.ShouldBe( HttpStatusCode.OK, await r.Content.ReadAsStringAsync() );
        Handlers.Called.ShouldBe( 1 );
    }

    [Test]
    public async Task a_third_party_posts_a_command_to_its_api_route_and_reads_its_result_Async()
    {
        await using var runningServer = await CreateServerAsync();
        var pocoDirectory = runningServer.Services.GetRequiredService<PocoDirectory>();
        var body = pocoDirectory.Create<IMockCommand>( c => { c.DeviceName = "Device1"; c.Count = 3; } ).ToString();
        Throw.DebugAssert( body != null );

        var r = await runningServer.Client.PostJsonAsync( "/api/mock", body );
        r.StatusCode.ShouldBe( HttpStatusCode.OK, await r.Content.ReadAsStringAsync() );
        var result = await pocoDirectory.GetCrisResultAsync( r );
        result.Result.ShouldBe( "Device1:3" );
        result.ValidationMessages.ShouldBeNull();
    }

    [Test]
    public async Task a_command_with_a_declared_route_is_refused_on_an_api_route_Async()
    {
        await using var runningServer = await CreateServerAsync();
        Handlers.Called = 0;
        var r = await runningServer.Client.PostJsonAsync( "/api/routed", "{}" );
        r.StatusCode.ShouldBe( HttpStatusCode.BadRequest );
        (await r.Content.ReadAsStringAsync()).ShouldContain( "must be sent to \\u0027/.cris/routed\\u0027" );
        Handlers.Called.ShouldBe( 0 );
    }

    [Test]
    public async Task a_command_that_is_not_public_is_refused_on_an_api_route_Async()
    {
        await using var runningServer = await CreateServerAsync();
        Handlers.Called = 0;
        var r = await runningServer.Client.PostJsonAsync( "/api/internal", "{}" );
        r.StatusCode.ShouldBe( HttpStatusCode.BadRequest );
        (await r.Content.ReadAsStringAsync()).ShouldContain( "is not accepted from HTTP" );
        Handlers.Called.ShouldBe( 0 );
    }

    static async Task<RunningAspNetServer> CreateServerAsync()
    {
        var configuration = TestHelper.CreateDefaultEngineConfiguration();
        configuration.FirstBinPath.Types.Add( typeof( IPlainApiCommand ),
                                              typeof( IRoutedApiCommand ),
                                              typeof( IInternalApiCommand ),
                                              typeof( IMockCommand ),
                                              typeof( Handlers ),
                                              typeof( RoutedPackage ),
                                              typeof( CrisAspNetService ) );
        configuration.FirstBinPath.EnsureTypeScriptConfigurationAspect( TestHelper.GetTypeScriptInlineTargetProjectPath( "CrisWebApi" ),
                                                                        typeof( IPlainApiCommand ),
                                                                        typeof( IRoutedApiCommand ) )
                                  .EnsureCrisFrontier();
        // A party: the "HttpEndpoint" feature serves the endpoint.
        // Its assembly is in the bin folder of the tests.
        configuration.FirstBinPath.Path = TestHelper.BinFolder;
        configuration.FirstBinPath.Assemblies.Add( AspNetServerTestHelperExtensions.HttpEndpointAssembly );
        var map = (await configuration.RunSuccessfullyAsync()).LoadMap();
        return await map.CreateRunningAspNetServerAsync( configureEndpoint: web =>
        {
            web.EnableCris();
            web.AppendApplicationBuilder( app =>
            {
                var routes = (WebApplication)app;
                routes.MapApiPost<IPlainApiCommand>( "/api/plain" );
                routes.MapApiPost<IRoutedApiCommand>( "/api/routed" );
                routes.MapApiPost<IInternalApiCommand>( "/api/internal" );
                routes.MapApiPost<IMockCommand>( "/api/mock" )
                      .Produces<string>( StatusCodes.Status200OK, "application/json" );
            } );
        } );
    }
}
