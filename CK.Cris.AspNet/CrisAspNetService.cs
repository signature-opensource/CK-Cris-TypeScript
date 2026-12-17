using CK.Core;
using CK.Cris.AmbientValues;
using CK.Poco.Exc.Json;
using CK.Setup;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace CK.Cris.AspNet;

/// <summary>
/// Primary service that handles frontend commands (or commands sent on http).
/// <para>
/// A command is accepted only on its route (see <see cref="CrisRouteAttribute"/>): the routes are generated on the commands.
/// </para>
/// </summary>
[CrisAspNetServiceEngine]
[SingletonContainerConfiguredService]
[AlsoRegisterType<CrisDirectory,
                  TypeScriptCrisCommandGenerator,
                  CommonPocoJsonSupport,
                  RawCrisReceiver,
                  ICrisCallResult,
                  CrisBackgroundExecutorService,
                  IAmbientValuesCollectCommand,
                  CrisCultureService>]
// Commands without ambient services are executed inline by the CrisExecutionContext resolved
// from the request services.
[AlsoRegisterType<CrisExecutionContext>]
// The contribution of the "/.cris" endpoints to the web applications of the host.
[AlsoRegisterType<CrisAspNetHosting>]
public class CrisAspNetService : ISingletonAutoService
{
    /// <summary>
    /// The default route of the commands: "/.cris".
    /// </summary>
    public static readonly PathString DefaultRoute = new PathString( "/.cris" );

    // Legacy: the HttpCrisSender route accepts the commands of the default route.
    static readonly PathString _netRoute = new PathString( "/.cris/net" );

    /// <summary>
    /// Generated code infrastructure: implemented by every command. The route is generated
    /// on the commands that have a declared route (see <see cref="CrisRouteAttribute"/>).
    /// </summary>
    public interface ICrisRouteImpl
    {
        /// <summary>
        /// Gets the declared route of the command. Null for the <see cref="DefaultRoute"/>.
        /// </summary>
        string? CrisRoute => null;
    }

    readonly RawCrisReceiver _validator;
    internal readonly PocoDirectory _pocoDirectory;
    readonly IPocoFactory<ICrisCallResult> _resultFactory;
    readonly IPocoFactory<ICrisResultError> _crisErrorResultFactory;

    /// <summary>
    /// Initializes a new <see cref="CrisAspNetService"/>.
    /// </summary>
    /// <param name="poco">The Poco directory.</param>
    /// <param name="validator">The raw validator service.</param>
    /// <param name="resultFactory">The AspNet result factory.</param>
    /// <param name="errorResultFactory">The Cris error factory.</param>
    public CrisAspNetService( PocoDirectory poco,
                              RawCrisReceiver validator,
                              IPocoFactory<ICrisCallResult> resultFactory,
                              IPocoFactory<ICrisResultError> errorResultFactory )
    {
        _pocoDirectory = poco;
        _validator = validator;
        _resultFactory = resultFactory;
        _crisErrorResultFactory = errorResultFactory;
    }

    /// <summary>
    /// Gets the route of a command: its declared route (see <see cref="CrisRouteAttribute"/>) or the <see cref="DefaultRoute"/>.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <returns>The route of the command.</returns>
    public static PathString GetRoute( IAbstractCommand command )
    {
        return ((ICrisRouteImpl)command).CrisRoute is string r ? new PathString( r ) : DefaultRoute;
    }

    /// <summary>
    /// Handles a command request parsed with the provided <paramref name="reader"/>: the command is validated and executed.
    /// <para>
    /// Only the public commands are received (an <c>[Internal]</c> or <c>[Private]</c> command is refused before its
    /// validation, on every route). When the incoming validation configures ambient services, the command executes inline
    /// in a scope built from them (see <see cref="CrisExecutionContext.ExecuteRootCommandInlineAsync"/>).
    /// </para>
    /// <para>
    /// Under "/.cris", a command is accepted only on its route (see <see cref="CrisRouteAttribute"/>). A request whose path
    /// is outside "/.cris" comes from a route that the host mapped (see CK.Cris.WebApi): it stands for the
    /// <see cref="DefaultRoute"/>, so a command that has a declared route is refused. Such a request is not handled by what
    /// protects "/.cris": the host is in charge of the caller.
    /// </para>
    /// <para>
    /// Any specific input processing or pre processing can be done by the <paramref name="reader"/> function.
    /// Output of the <see cref="ICrisCallResult"/> MUST use the returned TypeFilterName.
    /// </para>
    /// </summary>
    /// <param name="monitor">The monitor to use.</param>
    /// <param name="request">The http request.</param>
    /// <param name="reader">The payload reader.</param>
    /// <param name="currentCultureInfo">Optional current culture.</param>
    /// <param name="readOptions">Optional read options.</param>
    /// <param name="executeOverride">
    /// Optional execution override, called once the command is successfully validated: when it returns a task, the command
    /// is not executed here and the task's result is the command result. It returns null to let the command be executed here.
    /// (The authentication refuses the remote login callback command sent by a client this way.)
    /// </param>
    /// <param name="acceptAllExchangeable">
    /// Whether the request may name <see cref="AllExchangeableFilterName"/> instead of the filter of a client: a .NET sender
    /// (CK.Cris.HttpSender) is not a client application ("/.cris/auth" accepts it).
    /// </param>
    /// <returns>
    /// The command result and the <see cref="ExchangeableRuntimeFilter.Name"/> to use to send the response.
    /// When the request names no TypeFilterName or an invalid one (not the filter of a client, see <see cref="CrisClientFeature.FilterName"/>,
    /// nor an accepted <see cref="AllExchangeableFilterName"/>), this is <see cref="AllExchangeableFilterName"/> and the result is a
    /// validation error: the response should be a 400 Bad Request.
    /// </returns>
    public async Task<(ICrisCallResult Result, string TypeFilterName)> HandleRequestAsync( IActivityMonitor monitor,
                                                                                           HttpRequest request,
                                                                                           CommandRequestReader reader,
                                                                                           CurrentCultureInfo? currentCultureInfo = null,
                                                                                           PocoJsonImportOptions? readOptions = null,
                                                                                           Func<IAbstractCommand, Task<object?>?>? executeOverride = null,
                                                                                           bool acceptAllExchangeable = false )
    {
        // There is no try catch here and this is intended. An unhandled exception here
        // is an Internal Server Error that should bubble up.
        var requestServices = request.HttpContext.RequestServices;
        using( HandleIncomingCKDepToken( monitor, request, out var depToken ) )
        {
            // If we cannot read the command, it is considered as a Validation error.
            var readResult = await ReadCommandAsync( monitor,
                                                     request,
                                                     reader,
                                                     currentCultureInfo,
                                                     readOptions,
                                                     acceptAllExchangeable );
            Throw.DebugAssert( readResult.TypeFilterName != null );
            AmbientServiceHub? ambientServiceHub = null;
            IEnumerable<UserMessage> allValidationMessages = readResult.ValidationMessages.UserMessages;
            ICrisCallResult? result = readResult.ReadResultError;
            if( result == null )
            {
                // No read error => no validation error (and we have a command).
                Throw.DebugAssert( readResult.Command != null );
                // A command is accepted only on its route, and a route accepts only its commands.
                var expected = GetRoute( readResult.Command );
                // Outside "/.cris" (a route mapped by the host, see CK.Cris.WebApi), the request stands for the default route.
                var path = request.Path == _netRoute || !request.Path.StartsWithSegments( DefaultRoute )
                            ? DefaultRoute
                            : request.Path;
                if( path != expected )
                {
                    var refused = $"Command '{readResult.Command.CrisPocoModel.PocoName}' must be sent to '{expected}'.";
                    monitor.Warn( $"{refused} It has been sent to '{request.Path}'." );
                    readResult.ValidationMessages.Error( refused, "Cris.AspNet.RouteRefused" );
                    result = CreateValidationErrorResult( readResult.ValidationMessages.UserMessages, null );
                }
                // Only the public commands come from outside the System: never an [Internal] nor a [Private] one, whatever
                // the route (the type set of "/.cris/net" contains all the exchangeable commands).
                else if( readResult.Command.CrisPocoModel.Exposure != CrisExposure.Public )
                {
                    var refused = $"Command '{readResult.Command.CrisPocoModel.PocoName}' is not accepted from HTTP.";
                    monitor.Warn( ActivityMonitor.Tags.SecurityCritical, $"{refused} It is {readResult.Command.CrisPocoModel.Exposure}." );
                    readResult.ValidationMessages.Error( refused, "Cris.AspNet.ExposureRefused" );
                    result = CreateValidationErrorResult( readResult.ValidationMessages.UserMessages, null );
                }
            }
            if( result == null )
            {
                Throw.DebugAssert( readResult.Command != null );
                // Incoming command validation.
                CrisValidationResult validation = await _validator.IncomingValidateAsync( monitor, requestServices, readResult.Command );
                allValidationMessages = allValidationMessages.Concat( validation.ValidationMessages );
                if( !validation.Success )
                {
                    result = CreateValidationErrorResult( allValidationMessages, validation.LogKey );
                }
                ambientServiceHub = validation.AmbientServiceHub;
            }
            // No result so far: incoming validation succeeded. The execution may be overridden.
            if( result == null && executeOverride?.Invoke( readResult.Command! ) is Task<object?> overridden )
            {
                result = _resultFactory.Create();
                result.Result = await overridden;
                if( allValidationMessages.Any() ) result.ValidationMessages = allValidationMessages.ToList();
            }
            if( result == null )
            {
                Throw.DebugAssert( readResult.Command != null && readResult.TypeFilterName != null );
                // Don't combine incoming validation message here as we don't expose the executed command: the messages
                // are built below for the IAspNetCrisResult.
                // When the incoming validation configured ambient services, the command executes inline in a scope built
                // from them (nothing is queued: the request doesn't wait behind the background work).
                var execContext = requestServices.GetRequiredService<CrisExecutionContext>();
                IExecutedCommand executedCommand = ambientServiceHub != null
                                                    ? await execContext.ExecuteRootCommandInlineAsync( ambientServiceHub, readResult.Command )
                                                    : await execContext.ExecuteRootCommandAsync( readResult.Command );
                Throw.DebugAssert( executedCommand.DeferredExecutionContext == null );
                // Build the IAspNetCrisResult.
                result = _resultFactory.Create();
                result.Result = executedCommand.Result;
                if( allValidationMessages.Any() || executedCommand.ValidationMessages.Length > 0 )
                {
                    result.ValidationMessages = allValidationMessages
                                                    .Concat( executedCommand.ValidationMessages )
                                                    .ToList();
                }
            }
            var correlationToken = monitor.CreateToken();
            result.CorrelationId = correlationToken.ToString();
            // If its an error without LogKey, use the one of the correlation token.
            if( result.Result is ICrisResultError e && e.LogKey == null )
            {
                e.LogKey = correlationToken.Key;
            }
            // A Cris result HTTP status code must always be 200 OK (except on Internal Server Error).
            request.HttpContext.Response.StatusCode = 200;
            return (result, readResult.TypeFilterName);
        }
    }

    static IDisposable? HandleIncomingCKDepToken( IActivityMonitor monitor, HttpRequest request, out ActivityMonitor.Token? token )
    {
        // This handles the first valid token if multiple tokens are provided (and StringValues enumerator is fast).
        // Multiple tokens makes no real sense.
        foreach( var t in request.Headers["CKDepToken"] )
        {
            if( ActivityMonitor.Token.TryParse( t, out token ) )
            {
                return monitor.StartDependentActivity( token );
            }
            monitor.Warn( $"Invalid request CKDepToken header value: '{t}'. Ignored." );
        }
        token = null;
        return null;
    }

    record struct ReadResult( IAbstractCommand? Command, ICrisCallResult? ReadResultError, string TypeFilterName, UserMessageCollector ValidationMessages );

    async Task<ReadResult> ReadCommandAsync( IActivityMonitor monitor,
                                             HttpRequest request,
                                             CommandRequestReader reader,
                                             CurrentCultureInfo? currentCultureInfo,
                                             PocoJsonImportOptions? readOptions,
                                             bool acceptAllExchangeable )
    {
        currentCultureInfo ??= request.HttpContext.RequestServices.GetRequiredService<CurrentCultureInfo>();
        var messageCollector = new UserMessageCollector( currentCultureInfo );
        if( readOptions == null && !TryCreateJsonImportOptions( request, messageCollector, acceptAllExchangeable, out readOptions ) )
        {
            // If we cannot read the TypeFilterName then we use the "AllExchangeable" type set to return the validation error message.
            return new ReadResult( null, CreateValidationErrorResult( messageCollector.UserMessages, null ), AllExchangeableFilterName, messageCollector );
        }
        Throw.DebugAssert( "We now have a TypeFilterName.", readOptions.TypeFilterName != null );
        int length = -1;
        using( var buffer = Util.RecyclableStreamManager.GetStream() )
        {
            try
            {
                await request.Body.CopyToAsync( buffer );
                length = (int)buffer.Position;
                if( length > 0 )
                {
                    var cmd = await reader( monitor, request, _pocoDirectory, messageCollector, buffer.GetReadOnlySequence(), readOptions );
                    if( cmd != null )
                    {
                        if( messageCollector.ErrorCount > 0 )
                        {
                            using( monitor.OpenWarn( $"Command '{cmd}' has been successfuly read but {messageCollector.ErrorCount} error messages have been emitted." ) )
                            {
                                foreach( var e in messageCollector.UserMessages.Where( m => m.Level == UserMessageLevel.Error ) )
                                {
                                    monitor.Warn( e.Text );
                                }
                            }
                        }
                        return new ReadResult( cmd, null, readOptions.TypeFilterName, messageCollector );
                    }
                    else
                    {
                        if( messageCollector.ErrorCount == 0 )
                        {
                            monitor.Error( ActivityMonitor.Tags.ToBeInvestigated, "The command reader returned null but no error has been emitted." );
                            messageCollector.Error( "Request failed to be read without explicit error.", "Cris.AspNet.ReadNullCommandMissingError" );
                        }
                    }
                }
                else
                {
                    messageCollector.Error( "Unable to read Command Poco from empty request body.", "Cris.AspNet.EmptyBody" );
                }
                return new ReadResult( null, CreateValidationErrorResult( messageCollector.UserMessages, null ), readOptions.TypeFilterName, messageCollector );
            }
            catch( Exception ex )
            {
                messageCollector.Error( $"Unable to read Command Poco from request body (byte length = {length}).", "Cris.AspNet.ReadCommandFailed" );
                // The body is never logged: it may contain sensitive data (a login password for instance).
                using var gError = monitor.OpenError( messageCollector.UserMessages[^1].Message.CodeString, ex );
                return new ReadResult( null, CreateValidationErrorResult( messageCollector.UserMessages, gError.GetLogKeyString() ), readOptions.TypeFilterName, messageCollector );
            }
        }
    }

    /// <summary>
    /// Helper that reads optional "UsePascalCase", "Indented", "TypeLess", "UnsafeRelaxedJsonEscaping", "FullUserMessages"
    /// and optionally "SkipValidation" keys from request's query to build the options that can be used
    /// to write the json result.
    /// <para>
    /// The user messages are written in their <see cref="UserMessageSimplifiedFormat.Simple"/> format, unless the
    /// "FullUserMessages" key is present: a .NET client (the CK.Cris.HttpSender) reads only the full format.
    /// </para>
    /// <para>
    /// Using the <see cref="System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping"/> is not recommended. 
    /// </para>
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <param name="typeFilterName">
    /// The <see cref="ExchangeableRuntimeFilter.Name"/> to use.
    /// Must be the filter of a client ("Client:{Name}", see <see cref="CrisClientFeature.FilterName"/>) or
    /// <see cref="AllExchangeableFilterName"/> (a .NET sender on "/.cris/auth") otherwise an <see cref="ArgumentException"/> is thrown.
    /// </param>
    /// <param name="skipValidation">
    /// It is safer for <see cref="JsonWriterOptions.SkipValidation"/> to be false except when using generated serialization code.
    /// Since this helper doesn't know how the Json will actually be serialized, this defaults to false.
    /// By setting this to null, it is up to the caller to decide whether json validation must be skipped or not. 
    /// </param>
    /// <returns>The export options to use.</returns>
    public virtual PocoJsonExportOptions CreateJsonExportOptions( HttpRequest request,
                                                                  string typeFilterName,
                                                                  bool? skipValidation = false )
    {
        Throw.CheckArgument( IsClientFilterName( typeFilterName ) || typeFilterName == AllExchangeableFilterName );
        bool usePascalCase = request.Query["UsePascalCase"].Count != 0;
        bool indented = request.Query["Indented"].Count != 0;
        bool typeLess = request.Query["TypeLess"].Count != 0;
        bool fullUserMessages = request.Query["FullUserMessages"].Count != 0;
        if( !skipValidation.HasValue ) skipValidation = request.Query["SkipValidation"].Count != 0;
        var encoder = request.Query["UnsafeRelaxedJsonEscaping"].Count != 0
                        ? System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                        : System.Text.Encodings.Web.JavaScriptEncoder.Default;
        var o = new PocoJsonExportOptions()
        {
            UserMessageFormat = fullUserMessages ? UserMessageSimplifiedFormat.None : UserMessageSimplifiedFormat.Simple,
            TypeFilterName = typeFilterName,
            UseCamelCase = !usePascalCase,
            TypeLess = typeLess,
            WriterOptions = new JsonWriterOptions()
            {
                Encoder = encoder,
                Indented = indented,
                SkipValidation = skipValidation.Value
            }
        };
        return o;
    }

    /// <summary>
    /// Helper that handles optional "TypeFilterName" and "AllowTrailingCommas" query string arguments
    /// to initialize a new <see cref="PocoJsonImportOptions"/>.
    /// The <see cref="PocoJsonImportOptions.TypeFilterName"/> is required: it must be the filter of a client of the App (the
    /// frontier of the client, see <see cref="CrisClientFeature.FilterName"/>). It restricts the types that can be read and
    /// written: the boundary of "/.cris" is the union of the frontiers of the clients (a caller can only pick one of them).
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <param name="messageCollector">The user message collector.</param>
    /// <param name="acceptAllExchangeable">Whether <see cref="AllExchangeableFilterName"/> is accepted (a .NET sender on "/.cris/auth").</param>
    /// <param name="importOptions">The resulting import options.</param>
    /// <returns>True on success, false on error.</returns>
    bool TryCreateJsonImportOptions( HttpRequest request,
                                     UserMessageCollector messageCollector,
                                     bool acceptAllExchangeable,
                                     [NotNullWhen( true )] out PocoJsonImportOptions? importOptions )
    {
        var typeFilterName = (string?)request.Query["TypeFilterName"];
        if( typeFilterName == null )
        {
            messageCollector.Error( "Missing TypeFilterName: it names the client that sends the command (\"Client:{Name}\").", "Cris.AspNet.MissingTypeFilterName" );
            importOptions = null;
            return false;
        }
        if( !(IsClientFilterName( typeFilterName ) || (acceptAllExchangeable && typeFilterName == AllExchangeableFilterName))
            || !((IPocoDirectoryExchangeGenerated)_pocoDirectory).RuntimeFilters.Any( f => f.Name == typeFilterName ) )
        {
            messageCollector.Error( $"Invalid TypeFilterName '{typeFilterName}'.", "Cris.AspNet.InvalidTypeFilterName" );
            importOptions = null;
            return false;
        }
        bool allowTrailingCommas = request.Query["AllowTrailingCommas"].Count != 0;
        importOptions = new PocoJsonImportOptions()
        {
            ReaderOptions = new JsonReaderOptions() { AllowTrailingCommas = allowTrailingCommas },
            TypeFilterName = typeFilterName
        };
        return true;
    }

    /// <summary>
    /// Standard <see cref="CommandRequestReader"/> of a payload that is a <see cref="IAbstractCommand"/> poco in JSON format.
    /// </summary>
    /// <param name="monitor">The monitor to use.</param>
    /// <param name="request">The http request.</param>
    /// <param name="pocoDirectory">The poco directory.</param>
    /// <param name="messageCollector">The message collector to use for errors, warnings and logs.</param>
    /// <param name="payload">The request payload.</param>
    /// <param name="readOptions">
    /// The reader options. <see cref="PocoJsonImportOptions.TypeFilterName"/> must be the filter of a client or
    /// <see cref="AllExchangeableFilterName"/> (a .NET sender on "/.cris/auth") otherwise an <see cref="ArgumentException"/> is thrown.
    /// </param>
    /// <returns>
    /// A non null command on success. When null, at least one <see cref="UserMessageLevel.Error"/> message should be in the collector.
    /// </returns>
    public static ValueTask<IAbstractCommand?> StandardReadCommandAsync( IActivityMonitor monitor,
                                                                         HttpRequest request,
                                                                         PocoDirectory pocoDirectory,
                                                                         UserMessageCollector messageCollector,
                                                                         ReadOnlySequence<byte> payload,
                                                                         PocoJsonImportOptions readOptions )
    {
        Throw.CheckArgument( IsClientFilterName( readOptions.TypeFilterName ) || readOptions.TypeFilterName == AllExchangeableFilterName );
        return DoStandardReadAsync( monitor, request, pocoDirectory, messageCollector, payload, readOptions );
    }

    /// <summary>
    /// The name of the run time filter of every exchangeable type: "AllExchangeable". "/.cris/net" reads with it, and a .NET
    /// sender (CK.Cris.HttpSender) names it on "/.cris/auth": it is not a client application.
    /// </summary>
    public const string AllExchangeableFilterName = "AllExchangeable";

    /// <summary>
    /// Gets whether a name is the name of the run time filter of a client ("Client:{Name}", see <see cref="CrisClientFeature.FilterName"/>).
    /// </summary>
    /// <param name="name">The name to test.</param>
    /// <returns>True when the name is a client filter name.</returns>
    public static bool IsClientFilterName( string name ) => name.Length > CrisClientFeature.FilterPrefix.Length
                                                             && name.StartsWith( CrisClientFeature.FilterPrefix, StringComparison.Ordinal );

    internal static ValueTask<IAbstractCommand?> DoStandardReadAsync( IActivityMonitor monitor,
                                                                      HttpRequest request,
                                                                      PocoDirectory pocoDirectory,
                                                                      UserMessageCollector messageCollector,
                                                                      ReadOnlySequence<byte> payload,
                                                                      PocoJsonImportOptions readOptions )
    {
        var poco = pocoDirectory.ReadJson( payload, readOptions );
        if( poco == null )
        {
            messageCollector.Error( "Received a null Poco.", "Cris.AspNet.ReceiveNullPoco" );
            return ValueTask.FromResult<IAbstractCommand?>( null );
        }
        if( poco is not IAbstractCommand c )
        {
            messageCollector.Error( $"Received Poco is not a Command but a '{((IPocoGeneratedClass)poco).Factory.Name}'.", "Cris.AspNet.NotACommand" );
            return ValueTask.FromResult<IAbstractCommand?>( null );
        }
        return ValueTask.FromResult<IAbstractCommand?>( c );
    }

    ICrisCallResult CreateValidationErrorResult( IEnumerable<UserMessage> messages, string? logKey )
    {
        ICrisCallResult result = _resultFactory.Create();
        ICrisResultError? error = _crisErrorResultFactory.Create();
        error.IsValidationError = true;
        error.LogKey = logKey;
        result.Result = error;

        var validationMessages = new List<UserMessage>();
        foreach( var message in messages )
        {
            if( message.Level == UserMessageLevel.Error )
            {
                error.Errors.Add( message );
            }
            validationMessages.Add( message );
        }
        result.ValidationMessages = validationMessages;
        return result;
    }

}
