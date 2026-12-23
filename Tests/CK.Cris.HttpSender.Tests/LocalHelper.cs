using CK.Auth;
using CK.Core;
using CK.Cris.AspNet;
using CK.Cris.AspNet.Authentication;
using CK.IO.Authentication;
using CK.IO.Authentication.Basic;
using CK.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static CK.Testing.MonitorTestHelper;

namespace CK.Cris.HttpSender.Tests;

static class LocalHelper
{
    /// <summary>
    /// Starts a server: the HTTP front of the authentication on a fake authentication center, the <paramref name="commands"/>
    /// and the <paramref name="otherTypes"/> (their handlers).
    /// </summary>
    public static async Task<RunningAspNetServer> CreateRunningServerAsync( string testName, Type[] commands, params Type[] otherTypes )
    {
        return await StartServerAsync( await CreateServerMapAsync( testName, commands, otherTypes ) );
    }

    /// <summary>
    /// Runs the engine for a server (see <see cref="CreateRunningServerAsync"/>) without starting it: a fixture
    /// runs it once, outside the CancelAfter budget of its tests.
    /// </summary>
    public static async Task<IStObjMap> CreateServerMapAsync( string testName, Type[] commands, params Type[] otherTypes )
    {
        var configuration = TestHelper.CreateDefaultEngineConfiguration();
        configuration.FirstBinPath.Types.Add( typeof( HttpCrisEndpointGenerator ),
                                              typeof( CrisAspNetAuthenticationPackage ),
                                              typeof( CrisAuthenticationService ),
                                              typeof( AuthenticationInfo ),
                                              typeof( AuthenticationInfoDefaultProvider ),
                                              typeof( IAuthenticationTokenReader ),
                                              typeof( IAuthenticationSessionOpener ),
                                              typeof( IAuthenticationSessionEndpoint ),
                                              // The endpoint side: the session command handlers.
                                              typeof( AuthenticationSessionEndpointService ),
                                              typeof( AuthenticationSessionHandlers ),
                                              typeof( BasicLoginHandler ),
                                              typeof( IBasicLoginCommand ),
                                              typeof( ILogoutSessionCommand ),
                                              typeof( IRefreshSessionCommand ),
                                              typeof( IImpersonateCommand ),
                                              typeof( IClearImpersonationCommand ),
                                              typeof( IStartLoginCommand ),
                                              typeof( IRemoteLoginCallbackCommand ),
                                              typeof( IGetLoginSchemesQCommand ),
                                              typeof( ILoginSchemeInfo ),
                                              typeof( ISessionResult ),
                                              typeof( IAuthenticationInfoPoco ),
                                              typeof( IActorInfoPoco ),
                                              typeof( CK.Cris.AmbientValues.AmbientValuesService ),
                                              typeof( IAuthAmbientValues ),
                                              typeof( ICultureAmbientValues ) );
        // The authentication center side (CK.Testing.Engine.Cris.Authentication): Albert (3712) logs in with "success".
        configuration.FirstBinPath.AddFakeAuthCenter();
        configuration.FirstBinPath.Types.Add( commands );
        configuration.FirstBinPath.Types.Add( otherTypes );
        // A client: its frontier lets in all the public commands ("/.cris/net", that the sender uses, reads all of them).
        var tsTypes = commands.Concat( [typeof( IBasicLoginCommand ), typeof( ILogoutSessionCommand ), typeof( IRefreshSessionCommand )] ).ToArray();
        configuration.FirstBinPath.Types.Add( tsTypes );
        configuration.FirstBinPath.EnsureTypeScriptConfigurationAspect( TestHelper.GetTypeScriptGeneratedOnlyTargetProjectPath( testName ) )
                                  .EnsureCrisFrontier();
        // A party: the "HttpEndpoint" feature serves the endpoint.
        // Its assembly is in the bin folder of the tests.
        configuration.FirstBinPath.Path = TestHelper.BinFolder;
        configuration.FirstBinPath.Assemblies.Add( AspNetServerTestHelperExtensions.HttpEndpointAssembly );
        return (await configuration.RunSuccessfullyAsync()).LoadMap();
    }

    /// <summary>
    /// Starts a server (a party) from the map of <see cref="CreateServerMapAsync"/>: its endpoint enables the Cris
    /// authentication and Cris (the map doesn't contain the real objects that contribute them).
    /// </summary>
    public static Task<RunningAspNetServer> StartServerAsync( IStObjMap map )
    {
        return map.CreateRunningAspNetServerAsync( configureEndpoint: web => web.EnableCrisAuthentication() );
    }

    public static async Task<IHost> CreateRunningCallerAsync( IStObjMap map, string serverAddress, CancellationToken cancellation = default, bool retry = false )
    {
        var callerBuilder = Host.CreateEmptyApplicationBuilder( new HostApplicationBuilderSettings { DisableDefaults = true, EnvironmentName = Environments.Development } );
        var c = callerBuilder.Configuration;
        c["AppIdentity:FullName"] = "Domain/$Caller";
        c["AppIdentity:Remotes:Server:Address"] = serverAddress;
        if( Debugger.IsAttached )
        {
            // One hour timeout when Debugger.IsAttached.
            c["AppIdentity:Remotes:Server:CrisHttpSender:Timeout"] = "00:01:00";
        }
        else if( !retry )
        {
            // Otherwise use the default 100 seconds timeout.
            c["AppIdentity:Remotes:Server:CrisHttpSender"] = "true";
        }
        // The retry is opt-in.
        if( retry ) c["AppIdentity:Remotes:Server:CrisHttpSender:Retry"] = "true";
        callerBuilder.Services.AddStObjMap( TestHelper.Monitor, map );
        map.ConfigureHost( callerBuilder );
        var caller = callerBuilder.CKBuild();
        await caller.StartAsync( cancellation );
        return caller;
    }
}
