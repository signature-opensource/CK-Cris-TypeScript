using CK.Core;
using CK.Cris;
using CK.Cris.AspNet;
using CK.Engine.ReaDI;
using CK.Setup.Cris;
using CK.TypeCache;
using CK.TypeScript.CodeGen;
using System;

namespace CK.Setup;

/// <summary>
/// Implements <see cref="HttpCrisEndpointGenerator"/>: in each TypeScript client of the App, it extends the TypeScript of
/// the commands (<see cref="TypeScriptCrisCode"/>) with the route of each command in its model (the routes of the
/// <see cref="CrisAspNetService"/>, <see cref="CrisRoutes"/>: the client and the server always agree) and generates the
/// <c>HttpCrisEndpoint</c>, that posts each command to its route with the filter of the client.
/// </summary>
[ReaDI]
sealed class HttpCrisEndpointGeneratorImpl : EngineAttributeImpl<ICachedType, HttpCrisEndpointGeneratorEngineAttribute>
{
    /// <summary>
    /// Subscribes to the TypeScript of the commands of the client. It takes the initializer of the client so that it is
    /// called before the code is generated.
    /// </summary>
    /// <param name="target">The TypeScript client.</param>
    /// <param name="initializer">The initializer of its TypeScript context.</param>
    /// <param name="code">The TypeScript of the commands of the client.</param>
    /// <param name="routes">The routes of the commands.</param>
    [ReaDI]
    public void AddHttpEndpoint( TypeScriptGenContext target, TypeScriptInitializer initializer, TypeScriptCrisCode code, CrisRoutes routes )
    {
        code.CommandModelGenerating += ( sender, e ) =>
        {
            if( routes.Find( e.Command ) is string route )
            {
                e.Members.Append( "override get route(): string|undefined { return " ).AppendSourceString( route ).Append( "; }" ).NewLine()
                         .NewLine();
            }
        };
        var filterName = code.Frontier.FilterName;
        code.EndpointGenerated += ( sender, e ) =>
        {
            // The HttpCrisEndpoint uses the CTSType: without the Json serialization, there is no endpoint.
            if( e.Context.PocoCodeGenerator.CTSTypeSystem != null )
            {
                GenerateCrisHttpEndpoint( e.Monitor, e.ModelFile, e.CrisEndpoint, e.Context.PocoCodeGenerator.CTSTypeSystem.CTSType, filterName );
            }
        };
    }

    static ITSFileType? GenerateCrisHttpEndpoint( IActivityMonitor monitor,
                                                  TypeScriptFile modelFile,
                                                  ITSFileType crisEndpoint,
                                                  ITSType ctsType,
                                                  string typeFilterName )
    {
        TypeScriptFile fHttpEndpoint = modelFile.Folder.FindOrCreateTypeScriptFile( "HttpCrisEndpoint.ts" );
        // Importing:
        // - the Model objects ICommand, ExecutedCommand and CrisError.
        // - The base CrisEndPoint.
        // - The IAspNetCrisResult server result model.
        // - Axios to send/receive the POST.
        // - The CTSType to serialize/deserialize.
        // - The IAspNetCrisResultError that must be transformed into a CrisError.

        // The AfterCodeGeneration detect monitor error or fatal.
        var axios = modelFile.Root.LibraryManager.RegisterLibrary( monitor, "axios", DependencyKind.PeerDependency );
        if( axios == null ) return null;
        axios.IsUsed = true;

        fHttpEndpoint.Imports.ImportFromFile( modelFile, "ICommand, ExecutedCommand, CrisError" );
        fHttpEndpoint.Imports.Import( crisEndpoint );
        fHttpEndpoint.Imports.EnsureImport( monitor, typeof( ICrisCallResult ) );
        fHttpEndpoint.Imports.ImportFromLibrary( axios, "AxiosInstance, AxiosHeaders, RawAxiosRequestConfig, isAxiosError" );
        fHttpEndpoint.Imports.Import( ctsType );
        fHttpEndpoint.Imports.EnsureImport( monitor, typeof( ICrisResultError ) );
        fHttpEndpoint.Imports.EnsureImport( monitor, typeof( UserMessageLevel ) );

        fHttpEndpoint.Body.Append( """
                            const defaultCrisAxiosConfig: RawAxiosRequestConfig = {
                                responseType: 'text',
                                headers: {
                                    common: new AxiosHeaders({
                                    'Content-Type': 'application/json'
                                    })
                                }
                            };

                            /**
                             * A hook on the commands sent by a HttpCrisEndpoint (see HttpCrisEndpoint.addHook).
                             * The authentication uses it: it adds the bearer token and updates the session state from the
                             * results of the session commands, whoever sends them.
                             **/
                            export interface HttpCrisEndpointHook {
                                /**
                                 * Called before a command is sent (the ambient values command included).
                                 * @param command The command to send.
                                 * @returns The headers to add to the request, if any.
                                 **/
                                getHeaders?( command: ICommand<unknown> ): Record<string,string>|undefined;
                                /**
                                 * Called when a command has been executed (or failed), before the sender receives it.
                                 * @param executed The executed command.
                                 **/
                                onExecuted?( executed: ExecutedCommand<unknown> ): void|Promise<void>;
                            }

                            """ );

        var httpCrisEndPoint = fHttpEndpoint.CreateType( "HttpCrisEndpoint", null, null );
        // Letf opened (closer on the part).
        httpCrisEndPoint.TypePart.Append( $$$"""
                            /**
                            * Http Cris Command endpoint. 
                            **/
                            export class HttpCrisEndpoint extends CrisEndpoint
                            {
                                #axios: AxiosInstance;
                                #crisEndpointUrl : string;
                                #query : string;
                                #hooks : Array<HttpCrisEndpointHook>;

                                /**
                                 * Gets the TypeFilterName that defines the exchangeable set of objects with the backend:
                                 * the filter of this client, its Cris frontier.
                                 */
                                public get typeFilterName() { return '{{{typeFilterName}}}'; }

                                /**
                                 * Replaceable axios configuration.
                                 */
                                public axiosConfig: RawAxiosRequestConfig; 

                                /**
                                 * Initializes a new HttpCrisEndpoint.  
                                 * @param axios The axios instance.
                                 * @param crisEndpointUrl The url of the "/.cris" route. Defaults to window.location.origin + '/.cris'.
                                 * A command with a declared route (like "/.cris/auth") is sent to this url followed by the rest of its route.
                                 */
                                constructor( axios: AxiosInstance, crisEndpointUrl?: string )
                                {
                                    super();
                                    if( !crisEndpointUrl ) crisEndpointUrl = window.location.origin + '/.cris';
                                    this.#axios = axios;
                                    const q = crisEndpointUrl.indexOf('?');
                                    this.#crisEndpointUrl = q < 0 ? crisEndpointUrl : crisEndpointUrl.substring( 0, q );
                                    this.#query = (q < 0 ? "?" : crisEndpointUrl.substring( q ) + "&") + "TypeFilterName={{{Uri.EscapeDataString( typeFilterName )}}}";
                                    this.#hooks = [];
                                    this.axiosConfig = defaultCrisAxiosConfig;
                                }

                                /**
                                 * Adds a hook on the sent commands. The hooks are called in the order of their registration.
                                 * @param hook The hook to add.
                                 */
                                public addHook( hook: HttpCrisEndpointHook ): void
                                {
                                    if( this.#hooks.indexOf( hook ) < 0 ) this.#hooks.push( hook );
                                }

                                /**
                                 * Removes a previously added hook.
                                 * @param hook The hook to remove.
                                 * @returns True if the hook has been found and removed, false otherwise.
                                 */
                                public removeHook( hook: HttpCrisEndpointHook ): boolean
                                {
                                    const i = this.#hooks.indexOf( hook );
                                    if( i < 0 ) return false;
                                    this.#hooks.splice( i, 1 );
                                    return true;
                                }

                                /**
                                 * Gets the url to which a command is sent: the url of its route.
                                 * @param command The command.
                                 * @returns The url to use.
                                 */
                                public getCommandUrl( command: ICommand<unknown> ): string
                                {
                                    const route = command.commandModel.route;
                                    // A declared route is "/.cris/..." (checked by the setup).
                                    return this.#crisEndpointUrl + (route ? route.substring( 6 ) : "") + this.#query;
                                }

                                protected override async doSendAsync<T>(command: ICommand<T>): Promise<ExecutedCommand<T>>
                                {
                                    let headers: Record<string,string>|undefined;
                                    for( const h of this.#hooks )
                                    {
                                        const more = h.getHeaders?.( command );
                                        if( more ) headers = { ...headers, ...more };
                                    }
                                    const executed = await this.#doSendAsync( command, headers );
                                    for( const h of this.#hooks )
                                    {
                                        // A hook error is logged: the sender always receives its ExecutedCommand.
                                        try { await h.onExecuted?.( executed ); }
                                        catch( e ) { console.error( "Error in a HttpCrisEndpoint hook.", e ); }
                                    }
                                    return executed;
                                }

                                async #doSendAsync<T>( command: ICommand<T>, headers: Record<string,string>|undefined ): Promise<ExecutedCommand<T>>
                                {
                                    try
                                    {
                                        const req = JSON.stringify(CTSType.toTypedJson(command));
                                        const config = headers
                                                        ? { ...this.axiosConfig, headers: { ...(<object>this.axiosConfig.headers), ...headers } }
                                                        : this.axiosConfig;
                                        const resp = await this.#axios.post(this.getCommandUrl( command ), req, config);
                                        const netResult = <CrisCallResult>CTSType["CrisCallResult"].nosj( JSON.parse(resp.data) );
                                        let r = netResult.result;
                                        if( r instanceof CrisResultError ) 
                                        {
                                            const errors = r.errors.filter( m => m.level === UserMessageLevel.Error ).map( m => m.message );
                                            r = new CrisError(command, r.isValidationError, errors, undefined, netResult.validationMessages, r.logKey);
                                        }
                                        return {command: command, result: <T|CrisError>r, validationMessages: netResult.validationMessages, correlationId: netResult.correlationId };
                                    }
                                    catch( e )
                                    {
                                        var error : Error;
                                        if( e instanceof Error)
                                        {
                                            error = e;
                                        }
                                        else
                                        {
                                            // Error.cause is a mess. Log it.
                                            console.error( e );
                                            error = new Error(`Unhandled error ${e}.`);
                                        }
                                        if( !isAxiosError( e ) )
                                        {
                                            // The server answered but its response cannot be read.
                                            return {command, result: new CrisError(command, false, ["Protocol error"], error, undefined, undefined, false )};
                                        }
                                        const status = e.response?.status;
                                        if( status !== undefined && !HttpCrisEndpoint.isTransientStatus( status ) )
                                        {
                                            // The server answered with an error: the connection is fine and retrying won't help.
                                            return {command, result: new CrisError(command, false, [`Server error (HTTP ${status}).`], error, undefined, undefined, false )};
                                        }
                                        // No response (network error, timeout) or a transient status.
                                        const retryAfter = HttpCrisEndpoint.parseRetryAfter( e.response?.headers?.["retry-after"] );
                                        if( retryAfter !== undefined ) this.setRetryAfter( retryAfter );
                                        this.setIsConnected(false);
                                        return {command, result: new CrisError(command, false, ["Communication error"], error )};
                                    }
                                }

                                /**
                                 * Gets whether an HTTP status is transient: the request can be retried later.
                                 * These are 408 (Request Timeout), 429 (Too Many Requests), 502 (Bad Gateway),
                                 * 503 (Service Unavailable) and 504 (Gateway Timeout).
                                 * @param status The HTTP status.
                                 * @returns True if the status is transient.
                                 */
                                public static isTransientStatus( status: number ): boolean
                                {
                                    return status === 408 || status === 429 || status === 502 || status === 503 || status === 504;
                                }

                                /**
                                 * Parses a Retry-After header value (delay in seconds or HTTP date).
                                 * @param value The header value.
                                 * @returns The delay in milliseconds or undefined.
                                 */
                                static parseRetryAfter( value: unknown ): number|undefined
                                {
                                    if( typeof value !== "string" || value.length === 0 ) return undefined;
                                    const seconds = Number( value );
                                    if( !Number.isNaN( seconds ) ) return seconds >= 0 ? seconds * 1000 : undefined;
                                    const date = Date.parse( value );
                                    return Number.isNaN( date ) ? undefined : Math.max( 0, date - Date.now() );
                                }
                            """ );
        return httpCrisEndPoint;
    }
}
