using CK.Auth;
using CK.Core;
using CK.Cris;
using CK.Cris.AspNet;
using CK.Cris.AspNet.Authentication;
using CK.IO.Authentication;
using CK.IO.Authentication.Basic;
using CK.IO.Authentication.Passkey;
using CK.IO.Authentication.Weak;
using CK.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using static CK.Testing.MonitorTestHelper;

namespace CK.Ng.Cris.AspNet.Authentication.Tests;

public class E2ETests
{
    [Test]
    public async Task CK_Ng_Cris_AspNet_Authentication_Tests_Async()
    {
        var targetProjectPath = TestHelper.GetTypeScriptInlineTargetProjectPath();

        var configuration = TestHelper.CreateDefaultEngineConfiguration();
        configuration.FirstBinPath.Path = TestHelper.BinFolder;
        configuration.FirstBinPath.Assemblies.Add( "CK.Ng.Cris.AspNet.Authentication.Basic" );
        configuration.FirstBinPath.Assemblies.Add( "CK.Ng.Cris.AspNet.Authentication.Weak" );
        configuration.FirstBinPath.Assemblies.Add( "CK.Ng.Cris.AspNet.Authentication.Passkey" );
        configuration.FirstBinPath.Types.Add( typeof( HttpCrisEndpointGenerator ),
                                              typeof( CrisAuthenticationService ),
                                              typeof( AuthenticationInfo ),
                                              typeof( AuthenticationInfoDefaultProvider ),
                                              typeof( IAuthenticationTokenReader ),
                                              typeof( IAuthenticationSessionEndpoint ),
                                              typeof( IBasicLoginCommand ),
                                              typeof( IWeakLoginCommand ),
                                              typeof( IStartPasskeyLoginCommand ),
                                              typeof( IPasskeyLoginCommand ),
                                              typeof( IStartPasskeyRegistrationCommand ),
                                              typeof( IPasskeyRegistrationCommand ),
                                              typeof( IPasskeyRegistrationResult ),
                                              typeof( ILogoutSessionCommand ),
                                              typeof( IRefreshSessionCommand ),
                                              typeof( ISessionResult ),
                                              typeof( IAuthenticationInfoPoco ),
                                              typeof( IActorInfoPoco ),
                                              typeof( CK.Cris.AmbientValues.AmbientValuesService ),
                                              typeof( IAuthAmbientValues ),
                                              typeof( ICultureAmbientValues ) );
        // The authentication center side (CK.Testing.Engine.Cris.Authentication): Albert (3712) logs in with "success", the weak
        // "Operator", the passkey ceremonies. The Ng packages bring the session command handlers.
        configuration.FirstBinPath.AddFakeAuthCenter();
        configuration.FirstBinPath.Types.Add( typeof( IBasicLoginCommand ), typeof( ILogoutSessionCommand ) );
        configuration.FirstBinPath.EnsureTypeScriptConfigurationAspect( targetProjectPath ).EnsureCrisFrontier();
        // A party: the "HttpEndpoint" feature serves the endpoint, that enables the Cris authentication and Cris (idempotent:
        // the contribution of the package does it when its real object is in the map).
        configuration.FirstBinPath.Assemblies.Add( AspNetServerTestHelperExtensions.HttpEndpointAssembly );
        var map = (await configuration.RunSuccessfullyAsync()).LoadMap();

        await using var runningServer = await map.CreateRunningAspNetServerAsync( configureEndpoint: web => web.EnableCrisAuthentication() );
        // "Oidc.Microsoft" cannot elevate an actor to the Critical level.
        var center = runningServer.Services.GetRequiredService<FakeAuthCenterOperations>();
        center.LoginSchemes.Clear();
        center.LoginSchemes.AddRange( [("Basic", TimeSpan.FromMinutes( 5 )),
                                       ("Oidc.Google", TimeSpan.FromMinutes( 5 )),
                                       ("Oidc.Microsoft", TimeSpan.Zero),
                                       ("Passkey", TimeSpan.FromMinutes( 5 ))] );
        await using var runner = TestHelper.CreateTypeScriptRunner( targetProjectPath, runningServer.ServerAddress );
        await TestHelper.SuspendAsync( resume => resume );
        runner.Run();
    }
}
