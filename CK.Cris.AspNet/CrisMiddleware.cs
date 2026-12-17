using CK.Core;
using CK.Poco.Exc.Json;
using Microsoft.AspNetCore.Http;
using System;
using System.Threading.Tasks;

namespace CK.Cris.AspNet;

/// <summary>
/// Middleware that handles "/.cris" requests from javascript frontend (and "/.cris/net" for Http command senders).
/// </summary>
public class CrisMiddleware
{
    static readonly PathString _crisPath = new PathString( "/.cris" );
    static readonly PathString _netPath = new PathString( "/net" );
    /// <summary>
    /// Gets the options that write the result of a request whose TypeFilterName is missing or invalid (not the filter of a
    /// client): the result is a validation error that carries only messages, written with the "AllExchangeable" set, and
    /// the response is a 400 Bad Request.
    /// </summary>
    public static PocoJsonExportOptions InvalidFilterWriteOptions { get; } = new PocoJsonExportOptions()
    {
        UserMessageFormat = UserMessageSimplifiedFormat.Simple,
        TypeFilterName = "AllExchangeable"
    };
    readonly RequestDelegate _next;
    readonly CrisAspNetService _service;

    /// <summary>
    /// Initializes a new <see cref="CrisMiddleware"/>.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    /// <param name="service">The Cris AspNet service.</param>
    public CrisMiddleware( RequestDelegate next, CrisAspNetService service )
    {
        Throw.CheckNotNullArgument( next );
        _next = next;
        _service = service;
    }

    /// <summary>
    /// Handles the command on "/.cris" path.
    /// </summary>
    /// <param name="ctx">The current context.</param>
    /// <param name="monitor">The request scoped monitor.</param>
    /// <returns>The awaitable.</returns>
    public async Task InvokeAsync( HttpContext ctx, IActivityMonitor monitor )
    {
        if( ctx.Request.Path.StartsWithSegments( _crisPath, out PathString remainder ) )
        {
            if( !HttpMethods.IsPost( ctx.Request.Method ) )
            {
                ctx.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            }
            else if( !remainder.StartsWithSegments( _netPath ) && !IsJsonContent( ctx.Request ) )
            {
                // A text/plain or form POST is a "simple" request that a browser sends cross-site without preflight.
                ctx.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            }
            else
            {
                ctx.Response.StatusCode = 200;
                SetJsonResponseHeaders( ctx.Response );
                // Front applications uses /.cris.
                // HttpCrisSender uses /.cris/net path (legacy: it disappears with the CK.Cris.HttpSender).
                bool isNetPath = remainder.StartsWithSegments( _netPath );

                // For client applications the required "TypeFilterName" query string names the filter of the client (its
                // frontier, "Client:{Name}") and a PocoJsonImportOptions is computed from it (with other options).
                //
                // For a HttpCrisSender we use the PocoJsonImportOptions.Default ("AllExchangeable" type set). This is NOT ideal:
                // the /.cris/net path allows all the exchangeable commands, but the HttpCrisSender is a temporary solution that will
                // be replaced with the Transport feature. If it stays here, it SHOULD be refactored to use a type set (or a family)
                // explicitly defined or its identity should be enforced.
                //
                var readOptions = isNetPath
                                    ? PocoJsonImportOptions.Default
                                    : null;

                // The public CrisAspNetService.StandardReadCommandAsync helper checks that the TypeFilterName is a client filter.
                // The internal DoStandardReadAsync does the job with no check.
                CommandRequestReader reader = isNetPath
                                                ? CrisAspNetService.DoStandardReadAsync
                                                : CrisAspNetService.StandardReadCommandAsync;

                var (result, typeFilterName) = await _service.HandleRequestAsync( monitor,
                                                                                  ctx.Request,
                                                                                  reader,
                                                                                  currentCultureInfo: null,
                                                                                  readOptions );

                PocoJsonExportOptions writeOptions;
                if( isNetPath )
                {
                    // There is no option for /.cris/net: the .NET clients read the full UserMessage (UserMessageFormat.None).
                    // This uses the "AllExchangeable" Poco type set (the default TypeFilterName).
                    writeOptions = PocoJsonExportOptions.Default;
                }
                else if( !CrisAspNetService.IsClientFilterName( typeFilterName ) )
                {
                    // The request's TypeFilterName is missing or invalid (unknown or not a client filter): this is a bad request.
                    // The result is a validation error (it carries only messages): it is written with the "AllExchangeable" set.
                    ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                    writeOptions = InvalidFilterWriteOptions;
                }
                else
                {
                    // For front applications, the writer uses the TypeFilterName of the input.
                    // The CreateJsonExportOptions helper creates a PocoJsonExportOptions from the request and
                    // the TypeFilterName obtained for the reader.
                    // This always use AlwaysExportSimpleUserMessage = true.
                    writeOptions = _service.CreateJsonExportOptions( ctx.Request, typeFilterName, skipValidation: true );
                }

                // If the returned result (that is a IAspNetCrisResult Poco) is fotlered out, this is a serious issue: this type
                // is always in the filter of a client (the protocol of "/.cris").
                if( !_service._pocoDirectory.WriteJson( ctx.Response.BodyWriter, result, withType: false, writeOptions ) )
                {
                    Throw.CKException( $"Poco '{result.GetType().FullName}' has been filtered out by '{typeFilterName}' ExchangeableRuntimeFilter." );
                }
            }
        }
        else
        {
            await _next( ctx );
        }
    }

    /// <summary>
    /// Gets whether the request content is JSON ("application/json", with any parameter).
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>True if the request content is JSON.</returns>
    public static bool IsJsonContent( HttpRequest request )
    {
        var t = request.ContentType;
        return t != null && (t.Equals( "application/json", StringComparison.OrdinalIgnoreCase )
                             || t.StartsWith( "application/json;", StringComparison.OrdinalIgnoreCase ));
    }

    /// <summary>
    /// Sets the headers of a JSON response: its Content-Type and "X-Content-Type-Options: nosniff" (the browser must not
    /// guess another type).
    /// </summary>
    /// <param name="response">The response.</param>
    public static void SetJsonResponseHeaders( HttpResponse response )
    {
        response.ContentType = "application/json; charset=utf-8";
        response.Headers["X-Content-Type-Options"] = "nosniff";
    }

}
