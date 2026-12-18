using CK.AppIdentity;
using CK.Auth;
using CK.Core;
using CK.IO.Authentication;
using CK.IO.Authentication.Basic;
using CK.Testing;
using Shouldly;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static CK.Testing.MonitorTestHelper;

namespace CK.Cris.HttpSender.Tests;


public partial interface IFullCommand : ICommand, ICommandAuthNormal, ICommandAuthImpersonation, ICommandAuthDeviceId, ICommandCurrentCulture
{
    string Prefix { get; set; }
}

public sealed class FullCommandService : ISingletonAutoService
{
    static DateTime _start;
    static long GetDeltaMS() => (DateTime.UtcNow - _start).Ticks / TimeSpan.TicksPerMillisecond;
    static readonly List<string> _messages = new List<string>();
    public static void Start()
    {
        _start = DateTime.UtcNow;
        _messages.Clear();
    }
    public static void ClearMessage()
    {
        lock( _messages ) _messages.Clear();
    }
    public static void AddMessage( string message )
    {
        lock( _messages ) _messages.Add( message );
    }
    public static int MessageCount
    {
        get
        {
            lock( _messages ) return _messages.Count;
        }
    }

    public static string MessageAt( int i )
    {
        lock( _messages ) return _messages[i];
    }

    [CommandHandler]
    public void Handle( IFullCommand c, AuthenticationInfo auth, CurrentCultureInfo culture )
    {
        AddMessage( $"{c.Prefix}-{auth.Actor.ActorName}-{auth.ActualActor.ActorName}-{auth.DeviceId}-{culture.CurrentCulture.Name}-{GetDeltaMS()}" );
    }

    [LocalEventHandler]
    public void OnDelayedCommandExecuted( IDelayedCommandExecutedEvent e )
    {
        if( e.Command is IFullCommand c )
        {
            AddMessage( $"EVENT: {c.Prefix}" );
        }
    }
}

[TestFixture]
public class DelayedCommandTests
{
    // The ExecutionDate of a delayed command must still be in the future when the server receives it: a short
    // delay makes the test fail on a loaded machine (a World build).
    static readonly TimeSpan _executionDelay = TimeSpan.FromSeconds( 2 );

    IStObjMap _serverMap = null!;
    IStObjMap _callerMap = null!;

    // The engine runs load all the assemblies and generate code: this takes time (especially in Debug
    // and on a loaded machine) and is outside the CancelAfter budget of the test.
    [OneTimeSetUp]
    public async Task CreateMapsAsync()
    {
        // We need the fr culture for this test.
        NormalizedCultureInfo.EnsureNormalizedCultureInfo( "fr" );

        _serverMap = await LocalHelper.CreateServerMapAsync( nameof( simple_delayed_command_Async ),
                                                             [typeof( IDelayedCommand ), typeof( IFullCommand )],
                                                             typeof( CrisDelayedCommandService ),
                                                             typeof( IDelayedCommandExecutedEvent ),
                                                             typeof( FullCommandService ) );

        var callerConf = TestHelper.CreateDefaultEngineConfiguration();
        callerConf.FirstBinPath.Types.Add( typeof( IDelayedCommand ),
                                           typeof( IFullCommand ),
                                           typeof( IBasicLoginCommand ),
                                           typeof( ILogoutSessionCommand ),
                                           typeof( IRefreshSessionCommand ),
                                           typeof( ISessionResult ),
                                           typeof( IAuthenticationInfoPoco ),
                                           typeof( IActorInfoPoco ),
                                           typeof( CrisDirectory ),
                                           typeof( CommonPocoJsonSupport ),
                                           typeof( ApplicationIdentityService ),
                                           typeof( PartyComponentDirectory ),
                                           typeof( AppIdentityConfiguration ),
                                           typeof( CrisHttpSenderFeatureDriver ),
                                                          // The options of the feature: "Retry".
                                                          typeof( PartyComponentOptionDirectory ),
                                                          typeof( CrisHttpSenderRetryOption ) );
        _callerMap = (await callerConf.RunSuccessfullyAsync()).LoadMap();
    }

    [CancelAfter( 25000 )]
    [Test]
    public async Task simple_delayed_command_Async( CancellationToken cancellation )
    {
        await using var runningServer = await LocalHelper.StartServerAsync( _serverMap );

        var serverAddress = runningServer.ServerAddress;
        using var runningCaller = await LocalHelper.CreateRunningCallerAsync( _callerMap, serverAddress, cancellation );

        var callerPoco = runningCaller.Services.GetRequiredService<PocoDirectory>();
        var sender = runningCaller.Services.GetRequiredService<ApplicationIdentityService>().Remotes
                                                .Single( r => r.PartyName == "$Server" )
                                                .GetRequiredFeature<CrisHttpSender>();

        FullCommandService.Start();

        // Login Albert.
        var loginCommand = callerPoco.Create<IBasicLoginCommand>( c =>
        {
            c.UserName = "Albert";
            c.Password = "success";
        } );
        var loginAlbert = await sender.SendAndGetResultOrThrowAsync( TestHelper.Monitor, loginCommand, cancellationToken: cancellation );
        loginAlbert.Info.UnsafeActor.ActorName.ShouldBe( "Albert" );

        // IFullCommand requires Normal authentication. 
        // Using Albert and the device identifier.
        var fullCommand = callerPoco.Create<IFullCommand>();
        fullCommand.Prefix = "n°1";
        fullCommand.ActorId = loginAlbert.Info.UnsafeActor.ActorId;
        fullCommand.ActualActorId = loginAlbert.Info.UnsafeActualActor.ActorId;
        fullCommand.DeviceId = loginAlbert.Info.DeviceId;

        // Baseline: Albert (null current culture name): this is executed in the Global DI context.
        await sender.SendOrThrowAsync( TestHelper.Monitor, fullCommand, cancellationToken: cancellation );
        FullCommandService.MessageAt( 0 ).ShouldMatch( "n°1-Albert-Albert-the-device-en-.*" );

        // Delayed command now. It requires a Normal authentication: without the ActorId, it is refused.
        var delayed = callerPoco.Create<IDelayedCommand>();
        delayed.Command = fullCommand;
        delayed.ExecutionDate = DateTime.UtcNow.Add( _executionDelay );
        var anonymous = await sender.SendAsync( TestHelper.Monitor, delayed, cancellationToken: cancellation );
        anonymous.Result.ShouldBeAssignableTo<ICrisResultError>().ShouldNotBeNull().IsValidationError.ShouldBeTrue( "Its ActorId is not the authenticated actor." );
        FullCommandService.MessageCount.ShouldBe( 1, "Nothing has been stored." );
        delayed.ActorId = loginAlbert.Info.UnsafeActor.ActorId;

        FullCommandService.ClearMessage();
        // The date is set again: the refused send above may have consumed the delay.
        delayed.ExecutionDate = DateTime.UtcNow.Add( _executionDelay );
        await sender.SendOrThrowAsync( TestHelper.Monitor, delayed, cancellationToken: cancellation );
        while( FullCommandService.MessageCount < 2 )
        {
            await Task.Delay( 50, cancellation );
        }
        FullCommandService.MessageAt( 0 ).ShouldMatch( "n°1-Albert-Albert-the-device-en-.*" );
        FullCommandService.MessageAt( 1 ).ShouldBe( "EVENT: n°1" );

        delayed.ExecutionDate = DateTime.UtcNow.Add( _executionDelay );
        fullCommand.DeviceId = "not-the-device-id";
        var executedCommand = await sender.SendAsync( TestHelper.Monitor, delayed, cancellationToken: cancellation );

        var error = executedCommand.Result as ICrisResultError;
        Throw.DebugAssert( error is not null );
        error = (ICrisResultError)executedCommand.Result!;
        error.IsValidationError.ShouldBeTrue();
        error.Errors[0].Text.ShouldStartWith( "Invalid device identifier: " );

        // Logout.
        await sender.SendOrThrowAsync( TestHelper.Monitor, callerPoco.Create<ILogoutSessionCommand>(), cancellationToken: cancellation );

        // No more allowed.
        delayed.ExecutionDate = DateTime.UtcNow.Add( _executionDelay );
        executedCommand = await sender.SendAsync( TestHelper.Monitor, delayed, cancellationToken: cancellation );
        error = executedCommand.Result as ICrisResultError;
        Throw.DebugAssert( error is not null );
        error = (ICrisResultError)executedCommand.Result!;
        error.IsValidationError.ShouldBeTrue();
        error.Errors[0].Text.ShouldStartWith( "Invalid actor identifier: " );

    }
}
