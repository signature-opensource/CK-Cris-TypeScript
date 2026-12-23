using CK.CodeGen;
using CK.Core;
using CK.Cris;
using CK.Cris.AmbientValues;
using CK.Engine.ReaDI;
using CK.Setup.Cris;
using CK.TypeCache;
using CK.TypeScript.CodeGen;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace CK.Setup;

/// <summary>
/// Implements <see cref="TypeScriptCrisCommandGenerator"/>: the TypeScript of the Cris commands, in the TypeScript clients
/// of the App. Such a client has a Cris frontier (see <see cref="CrisClientFeature"/>): its compiled type set is the exact
/// set of the Poco types of the client (<see cref="TypeScriptInitializer.RestrictPocoTypes"/>). The TypeScript of a client is
/// a product of the client (<see cref="TypeScriptCrisCode"/>) that a transport extends: its command models and its endpoint.
/// </summary>
[ReaDI]
sealed partial class TypeScriptCrisCommandGeneratorImpl : EngineAttributeImpl<ICachedType, TypeScriptCrisCommandGeneratorEngineAttribute>
{
    /// <summary>
    /// The types that the TypeScript doesn't generate leave the frontiers of the TypeScript clients of the App, with the types
    /// that require them (<see cref="TypeScriptInitializer.NotGeneratedTypes"/>).
    /// </summary>
    /// <param name="app">The App.</param>
    /// <param name="narrowing">The narrowing of the frontiers of the clients.</param>
    /// <param name="clients">The TypeScript clients of the App. Null when the App has no TypeScript client.</param>
    [ReaDI]
    public void NarrowClients( AppGenContext app, CrisClientNarrowing narrowing, TypeScriptClients? clients = null )
    {
        if( clients == null ) return;
        foreach( var target in clients.Targets )
        {
            narrowing.Exclude( target.Configuration.Name, TypeScriptInitializer.NotGeneratedTypes );
        }
    }

    /// <summary>
    /// Adds the Cris code generator to the global generators of the TypeScript client.
    /// </summary>
    /// <param name="monitor">The monitor.</param>
    /// <param name="target">The TypeScript client.</param>
    /// <param name="initializer">The initializer of its TypeScript context.</param>
    /// <param name="crisDirectory">The Cris types of the App.</param>
    /// <param name="frontiers">The compiled frontiers of the clients.</param>
    /// <returns>The TypeScript of the commands of the client, null on error.</returns>
    [ReaDI]
    public TypeScriptCrisCode? AddCrisGenerator( IActivityMonitor monitor,
                                                 TypeScriptGenContext target,
                                                 TypeScriptInitializer initializer,
                                                 ICrisDirectoryServiceEngine crisDirectory,
                                                 CrisClientFrontiers frontiers )
    {
        var name = target.Configuration.Name;
        var frontier = frontiers.Find( name );
        if( frontier == null )
        {
            monitor.Error( $"The TypeScript client '{name}' has the TypeScript of the Cris commands but no \"{CrisClientAppBuilderContributor.FeatureName}\" feature: its frontier says which commands it sends. Add \"{CrisClientAppBuilderContributor.FeatureName}\": {{ \"{CrisClientAppBuilderContributor.FrontierKey}\": {{ \"Types\": [...] }} }} to the client (\"None\" for the protocol only, \"AllExchangeable\" for every public command, the assemblies of its commands with \"*, Assembly\")." );
            return null;
        }
        if( !CheckOnlyPublicCommands( monitor, initializer ) ) return null;
        initializer.RestrictPocoTypes( frontier.TypeSet,
                                       $"the Cris frontier of the client '{name}'",
                                       p => $"Add \"*, {p.Type.Assembly.GetName().Name}\" (or the type) to the \"{CrisClientAppBuilderContributor.FeatureName}:{CrisClientAppBuilderContributor.FrontierKey}:Types\" of the client '{name}'." );
        bool success = true;
        // The protocol types that the App has (UserMessageLevel is a Poco type only when a package registers it).
        foreach( var t in CrisClientFrontiers.ProtocolTypes )
        {
            if( frontier.TypeSet.TypeSystem.FindByType( t ) is IPocoType p && frontier.TypeSet.Contains( p ) )
            {
                success &= initializer.EnsureRegister( monitor, t, mustBePocoType: true );
            }
        }
        if( !success ) return null;
        var code = new TypeScriptCrisCode( target, frontier );
        initializer.AddGlobalGenerator( new CodeGen( crisDirectory, code ) );
        return code;
    }

    // The TypeScript type set is what a client application sends: an [Internal] or [Private] command never belongs to it
    // ("/.cris" refuses them anyway, and the frontier of the client never has them).
    static bool CheckOnlyPublicCommands( IActivityMonitor monitor, ITypeScriptContextInitializer initializer )
    {
        bool success = true;
        foreach( var r in initializer.RegisteredTypes.Values )
        {
            if( r.PocoType is not IPrimaryPocoType p || !typeof( IAbstractCommand ).IsAssignableFrom( p.Type ) ) continue;
            // All the interfaces of the family: the primary, the secondary and the abstract ones.
            var interfaces = p.SecondaryTypes.Select( s => s.Type ).Prepend( p.Type ).Concat( p.AllAbstractTypes.Select( a => a.Type ) );
            string? exposure = interfaces.Any( t => t.IsDefined( typeof( PrivateAttribute ), false ) )
                                ? "[Private]"
                                : interfaces.Any( t => t.IsDefined( typeof( InternalAttribute ), false ) )
                                    ? "[Internal]"
                                    : null;
            if( exposure != null )
            {
                // A package registers the nullable type: the message names the command.
                monitor.Error( $"Command '{p.NonNullable.ExternalOrCSharpName}' is {exposure}: it cannot be a TypeScript type (it is never received from a client application)." );
                success = false;
            }
        }
        return success;
    }

    sealed class CodeGen : ITSCodeGenerator
    {
        readonly ICrisDirectoryServiceEngine _crisDirectory;
        readonly TypeScriptCrisCode _code;
        TypeScriptFile? _modelFile;
        // These are defined in Cris/Model.ts.
        // OnResolveType returns theses parts for the implementation (they are implemented by design).
        ITSDeclaredFileType? _crisPoco;
        ITSDeclaredFileType? _abstractCommand;
        ITSDeclaredFileType? _command;
        //
        // We want the TypeScript AmbientValues class to be implemented in CrisEndpoint.ts:
        // - As a not exported class.
        // - Without comments.
        // - That implements the IAmbientValues interface.
        // We want the IAmbientValues to be the readonly façade of the private CrisEndpoint's AmbiantValues class.
        // - With readonly properties.
        // - With the comments.
        //
        // => But this is NOT easy. Postponed for the moment: the AmbientValues is currently exposed
        // as a ___a field by the CrisEndpoint and this is bad...
        //

        public CodeGen( ICrisDirectoryServiceEngine crisDirectory, TypeScriptCrisCode code )
        {
            _crisDirectory = crisDirectory;
            _code = code;
        }

        bool ITSCodeGenerator.StartCodeGeneration( IActivityMonitor monitor, TypeScriptContext context )
        {
            context.PocoCodeGenerator.PrimaryPocoGenerating += OnPrimaryPocoGenerating;
            context.PocoCodeGenerator.AbstractPocoGenerating += OnAbstractPocoGenerating;
            context.AfterDeferredCodeGeneration += GenerateCrisEndPointIfNeeded;
            return true;
        }

        // We don't add anything to the default IPocoType handling.
        bool ITSCodeGenerator.OnResolveObjectKey( IActivityMonitor monitor, TypeScriptContext context, RequireTSFromObjectEventArgs e ) => true;

        bool ITSCodeGenerator.OnResolveType( IActivityMonitor monitor,
                                             TypeScriptContext context,
                                             RequireTSFromTypeEventArgs builder )
        {
            var t = builder.Type;
            // Hooks:
            //   - ICommand and ICommand<TResult>: they are both implemented by ICommand<TResult = void> in Model.ts.
            //   - IAbstractCommand and ICrisPoco.
            // 
            // Model.ts also implements CommandModel<T>, ExecutedCommand<T>, and CrisError.
            //
            if( t.Namespace == "CK.Cris" )
            {
                if( t.Name == "ICommand" || (t.IsGenericTypeDefinition && t.Name == "ICommand`1") )
                {
                    EnsureCrisCommandModel( monitor, context );
                    builder.ResolvedType = _command;
                }
                else if( t.Name == "IAbstractCommand" )
                {
                    EnsureCrisCommandModel( monitor, context );
                    builder.ResolvedType = _abstractCommand;
                }
                else if( t.Name == "ICrisPoco" )
                {
                    EnsureCrisCommandModel( monitor, context );
                    builder.ResolvedType = _crisPoco;
                }
            }
            return true;
        }

        void OnAbstractPocoGenerating( object? sender, GeneratingAbstractPocoEventArgs e )
        {
            // Filtering out redundant ICommand, ICommand<T>: in TypeScript type name is
            // unique (both are handled by ICommand<TResult = void>).
            // On the TypeScript side, we have always a ICommand<T> where T can be void.

            // By filtering out the base interface it doesn't appear in the base interfaces
            // nor in the branded type. 
            if( HasICommand( e.AbstractPocoType, e.ImplementedInterfaces, out var mustRemoveICommand ) && mustRemoveICommand )
            {
                e.ImplementedInterfaces = e.ImplementedInterfaces.Where( i => i.Type != typeof( ICommand ) );
            }
        }

        void OnPrimaryPocoGenerating( object? sender, GeneratingPrimaryPocoEventArgs e )
        {
            if( e.PrimaryPocoType.Type == typeof( IAmbientValues ) )
            {
                // Generate the AmbientValuesOverride when generating the AmbientValues:
                // we use the AmbientValues fields.
                GenerateAmbientValuesOverride( e.PocoTypePart.File.Folder, e.Fields );
            }
            else if( HasICommand( e.PrimaryPocoType, e.ImplementedInterfaces, out var mustRemoveICommand ) )
            {
                if( mustRemoveICommand )
                {
                    e.ImplementedInterfaces = e.ImplementedInterfaces.Where( i => i.Type != typeof( ICommand ) );
                }
                e.PocoTypePart.File.Imports.ImportFromFile( EnsureCrisCommandModel( e.Monitor, e.TypeScriptContext ), "CommandModel" );

                var top = e.PocoTypePart.File.Body.CreatePart( top: true );
                top.Append( "class MyCommandModel extends CommandModel<" ).Append( e.TSGeneratedType.TypeName ).Append( "> {" ).NewLine()
                   .InsertPart( out var members );
                // A transport adds its members (over HTTP, the route of the command).
                if( _crisDirectory.Find( e.PrimaryPocoType ) is { } crisType )
                {
                    _code.RaiseCommandModelGenerating( new CrisCommandModelEventArgs( e.Monitor, crisType, members ) );
                }
                top.Append( "protected override doApplyAmbientValues( command: any, a: any, o: any ): void {" ).NewLine()
                   .InsertPart( out var applyPart )
                        .CloseBlock()
                    .CloseBlock();

                e.PocoTypePart.NewLine()
                    .Append( "get commandModel(): CommandModel<this> { return " ).Append( e.TSGeneratedType.TypeName ).Append( ".#m; }" ).NewLine()
                    .NewLine()
                    .Append( "static #m: MyCommandModel = new MyCommandModel();" )
                    .NewLine();

                bool atLeastOne = false;
                foreach( var f in e.Fields )
                {
                    Throw.DebugAssert( f.TSField.PocoField is IPrimaryPocoField );
                    var pocoField = (IPrimaryPocoField)f.TSField.PocoField;
                    // No need to test non nullable properties: ubiquitous values are nullable.
                    if( pocoField.Type.IsNullable && _crisDirectory.IsAmbientServiceValueField( pocoField ) )
                    {
                        // Documents it.
                        f.DocumentationExtension = b => b.AppendLine( "(This is a AmbientService Value.)", startNewLine: true );
                        // Adds the assignment: this property comes from its ambient value.
                        if( atLeastOne ) applyPart.NewLine();
                        // Generates:
                        // if( command.color === undefined ) command.color = o.color !== null ? o.color : a.color;
                        applyPart.Append( "if( command." ).Append( f.TSField.FieldName ).Append( " === undefined ) command." )
                            .Append( f.TSField.FieldName )
                            .Append( " = o." ).Append( f.TSField.FieldName ).Append( " !== null ? o." )
                            .Append( f.TSField.FieldName ).Append( " : a." ).Append( f.TSField.FieldName ).Append( ";" ).NewLine();
                        atLeastOne = true;
                    }
                }
                if( !atLeastOne ) applyPart.Append( "// This command has no AmbientValue property." ).NewLine();
            }

            static void GenerateAmbientValuesOverride( TypeScriptFolder endpointValuesFolder, ImmutableArray<TSNamedCompositeField> fields )
            {
                var b = endpointValuesFolder
                                    .FindOrCreateTypeScriptFile( "AmbientValuesOverride.ts" )
                                    .CreateType( "AmbientValuesOverride", null, null )
                                    .TypePart;
                b.Append( """
                /**
                * To manage endpoint values overrides, we use the null value to NOT override:
                *  - We decided to map C# null to undefined because working with both null
                *    and undefined is difficult.
                *  - Here, the null is used, so that undefined can be used to override with an undefined that will
                *    be a null value on the C# side.
                * All the properties are initialized to null in the constructor.
                **/

                """ )
                 .Append( "export class AmbientValuesOverride" )
                 .OpenBlock()
                 .InsertPart( out var propertiesPart )
                 .Append( "constructor()" )
                     .OpenBlock()
                     .InsertPart( out var ctorPart )
                     .CloseBlock();

                foreach( var f in fields )
                {
                    propertiesPart.Append( "public " )
                                  .Append( f.TSField.FieldName ).Append( ": " )
                                  .AppendTypeName( f.TSField.TSFieldType ).Append( "|null;" ).NewLine();
                    ctorPart.Append( "this." ).Append( f.TSField.FieldName ).Append( " = null;" ).NewLine();
                }

            }
        }

        static bool HasICommand( IPocoType t, IEnumerable<IAbstractPocoType> implementedInterfaces, out bool mustRemoveICommand )
        {
            IPocoType? typedResult = null;
            bool hasICommand = false;
            foreach( var i in implementedInterfaces )
            {
                if( i.GenericTypeDefinition?.Type == typeof( ICommand<> ) )
                {
                    var tResult = i.GenericArguments[0].Type;
                    if( typedResult != null )
                    {
                        // This has been already checked.
                        throw new CKException( $"{t} returns both '{typedResult}' and '{tResult}'." );
                    }
                    typedResult = tResult;
                }
                if( i.Type == typeof( ICommand ) )
                {
                    hasICommand = true;
                }
            }
            mustRemoveICommand = hasICommand && typedResult != null;
            return hasICommand || typedResult != null;
        }

        [MemberNotNull( nameof( _modelFile ), nameof( _command ), nameof( _abstractCommand ), nameof( _crisPoco ) )]
        TypeScriptFile EnsureCrisCommandModel( IActivityMonitor monitor, TypeScriptContext context )
        {
            if( _modelFile == null )
            {
                _modelFile = context.Root.Root.FindOrCreateTypeScriptFile( "CK/Cris/Model.ts" );
                GenerateCrisModelFile( monitor, context, _modelFile );
                _crisPoco = _modelFile.DeclareType( "ICrisPoco" );
                _abstractCommand = _modelFile.DeclareType( "IAbstractCommand" );
                _command = _modelFile.DeclareType( "ICommand" );
                // No need to keep this one: it is only here to be automatically
                // resolved from @local/ck-gen.
                _modelFile.DeclareType( "CrisError" );
            }
            Throw.DebugAssert( _command != null && _abstractCommand != null && _crisPoco != null );
            return _modelFile;

            static void GenerateCrisModelFile( IActivityMonitor monitor, TypeScriptContext context, TypeScriptFile fModel )
            {
                fModel.Imports.EnsureImport( monitor, typeof( SimpleUserMessage ) );
                fModel.Imports.EnsureImport( monitor, typeof( UserMessageLevel ) );
                fModel.Imports.ImportFromLocalCKGen( "CrisEndpoint" );

                var pocoType = context.Root.TSTypes.ResolveTSType( monitor, typeof( IPoco ) );
                // Imports the IPoco itself...
                pocoType.EnsureRequiredImports( fModel.Imports );

                fModel.Body.Append( """
                            export abstract class CommandModel<T extends IAbstractCommand> {
                                /**
                                 * Gets the declared route of the command (like "/.cris/auth").
                                 * Undefined for the default "/.cris" route.
                                 **/
                                get route(): string|undefined { return undefined; }

                                applyAmbientValues( command: T, endpoint: CrisEndpoint ): void {
                                    const visited = new Set<{}>();
                                    this.#doApply( command, endpoint, visited );
                                };

                                #doApply( command: IAbstractCommand, endpoint: CrisEndpoint, visited: Set<{}> ): void {
                                    this.doApplyAmbientValues( command, endpoint.___a, endpoint.ambientValuesOverride );
                                    for( const key in command ) {
                                        if( command.hasOwnProperty( key ) ) {
                                            this.#doApplyAny( (<any>command)[key], endpoint, visited );
                                        }
                                    }
                                }

                                #doApplyAny( obj: any, endpoint: CrisEndpoint, visited: Set<{}> ): void {
                                    if ( !obj || typeof obj !== 'object' || visited.has( obj ) ) {
                                        return;
                                    }
                                    visited.add( obj );
                                    if( this.#isCommand( obj ) ) {
                                        this.#doApply( <IAbstractCommand>obj, endpoint, visited );
                                    }
                                    else if( Array.isArray( obj ) ) {
                                        obj.forEach( item => this.#doApplyAny( item, endpoint, visited ) );
                                    }
                                    else if ( obj instanceof Map ) {
                                        for( const [key, value] of obj ) {
                                            this.#doApplyAny( value, endpoint, visited );
                                        }
                                    }
                                    else {
                                        for ( const key in obj ) {
                                            if ( obj.hasOwnProperty( key ) ) {
                                                this.#doApplyAny( obj[key], endpoint, visited );
                                            }
                                        }
                                    }
                                }

                                #isCommand(obj: any): obj is IAbstractCommand {
                                    return obj && obj.commandModel && typeof obj.commandModel.applyAmbientValues === 'function';
                                }
                                
                                protected abstract doApplyAmbientValues( command: any, a: any, o: any ): void;
                            }

                            /** 
                             * Abstraction of any Cris objects (currently only commands).
                             **/
                            export interface ICrisPoco extends IPoco
                            {
                                readonly _brand: IPoco["_brand"] & {"ICrisPoco": any};
                            }

                            /** 
                             * Command abstraction.
                             **/
                            export interface IAbstractCommand extends ICrisPoco
                            {
                                /** 
                                 * Gets the command model.
                                 **/
                                readonly commandModel: CommandModel<this>;

                                readonly _brand: ICrisPoco["_brand"] & {"ICommand": any};
                            }

                            /** 
                             * Command with or without a result.
                             * The C# ICommand (without result) is the TypeScript ICommand<void>.
                             **/
                            export interface ICommand<out TResult = void> extends IAbstractCommand {
                                readonly _brand: IAbstractCommand["_brand"] & {"ICommandResult": void extends TResult ? any : TResult};
                            }
                            
                            /** 
                             * Captures the result of a command execution.
                             **/
                            export type ExecutedCommand<T> = {
                                /** The executed command. **/
                                readonly command: ICommand<T>,
                                /** The execution result. **/
                                readonly result: CrisError | T,
                                /**
                                 * An optional list of UserMessageLevel.info, UserMessageLevel.warn or UserMessageLevel.error
                                 * messages issued by the validation of the command: there can be info or warn messages even if the 
                                 * command has been succesfully executed. 
                                 * Validation error messages also appear in the CrisError.messages.
                                 **/
                                readonly validationMessages?: Array<SimpleUserMessage>;
                                /** Optional correlation identifier. **/
                                readonly correlationId?: string
                            };
                            
                            /**
                             * Captures communication, validation or execution error.
                             **/
                            export class CrisError extends Error {
                               /**
                                * Get this error type.
                                */
                                public readonly errorType : "CommunicationError"|"ValidationError"|"ExecutionError";
                                /**
                                 * Gets the errors. At least one error is guaranteed to exist.
                                 */
                                public readonly errors: ReadonlyArray<string>; 
                                /**
                                 * Gets the validationMessages if any.
                                 */
                                public readonly validationMessages?: ReadonlyArray<SimpleUserMessage>; 
                                /**
                                 * The Error.cause support is a mess. This replaces it at this level. 
                                 */
                                public readonly innerError?: Error; 
                                /**
                                 * When defined, enables to find the backend log entry.
                                 */
                                public readonly logKey?: string; 
                                /**
                                 * Gets the command that failed.
                                 */
                                public readonly command: ICommand<unknown>;

                                /**
                                 * Initializes a new CrisError.
                                 * @param command The command that failed.
                                 * @param isValidationError True for a ValidationError.
                                 * @param errors At least one error message.
                                 * @param innerError Optional inner error.
                                 * @param validationMessages Optional validation messages.
                                 * @param logKey Optional backend log key.
                                 * @param isCommunicationError Whether this is a CommunicationError (the server could not be reached).
                                 * Defaults to true when an innerError is provided: an error with an innerError that the server
                                 * answered (like an HTTP 500) must set it to false to be an ExecutionError.
                                 */
                                constructor( command: ICommand<unknown>,
                                             isValidationError: boolean,
                                             errors: ReadonlyArray<string>,
                                             innerError?: Error,
                                             validationMessages?: ReadonlyArray<SimpleUserMessage>,
                                             logKey?: string,
                                             isCommunicationError?: boolean )
                                {
                                    super( errors[0] );
                                    this.command = command;
                                    this.errorType = isValidationError
                                                        ? "ValidationError"
                                                        : (isCommunicationError ?? !!innerError) ? "CommunicationError" : "ExecutionError";
                                    this.innerError = innerError;
                                    this.errors = errors;
                                    this.validationMessages = validationMessages;
                                    this.logKey = logKey;
                                }
                            }
                            
                            """ );
            }
        }

        void GenerateCrisEndPointIfNeeded( object? sender, EventMonitoredArgs e )
        {
            Throw.DebugAssert( sender is TypeScriptContext );
            // If model has not been created, skip everything.
            if( _modelFile != null )
            {
                TypeScriptContext context = (TypeScriptContext)sender;
                var crisEndpoint = GenerateCrisEndpoint( e.Monitor, context, _modelFile );
                // A transport generates its endpoint.
                _code.RaiseEndpointGenerated( new CrisEndpointGeneratedEventArgs( e.Monitor, context, _modelFile, crisEndpoint ) );
            }
        }

        static ITSFileType GenerateCrisEndpoint( IActivityMonitor monitor,
                                                 TypeScriptContext context,
                                                 TypeScriptFile modelFile )
        {
            TypeScriptFile fEndpoint = modelFile.Folder.FindOrCreateTypeScriptFile( "CrisEndpoint.ts" );

            // AmbientValuesOverride is in the same folder as AmbienValues.ts.
            var ambientValuesOverride = context.Root.TSTypes.FindByTypeName( "AmbientValuesOverride" );
            Throw.CheckState( "AmbientValuesOverride is automatically created in the same folder as AmbientValues.ts and IAmbientValues is a registered type.",
                                ambientValuesOverride != null );
            // Importing:
            // - the Model objects ICommand, ExecutedCommand and CrisError.
            // - The IAmbientValues and IAmbientValuesCollectCommand.
            // - The AmbientValuesOverride.
            fEndpoint.Imports.ImportFromFile( modelFile, "ICommand, ExecutedCommand, CrisError" );
            fEndpoint.Imports.EnsureImport( monitor, typeof( IAmbientValues ) );
            fEndpoint.Imports.EnsureImport( monitor, typeof( IAmbientValuesCollectCommand ) );
            fEndpoint.Imports.Import( ambientValuesOverride );

            var crisEndPoint = fEndpoint.CreateType( "CrisEndpoint", null, null );
            // Letf opened (closer on the part).
            crisEndPoint.TypePart.Append( """
                    /**
                    * Abstract Cris endpoint. 
                    * The doSendAsync protected method must be implemented.
                    */
                    export abstract class CrisEndpoint
                    {
                        #ambientValuesRequest: Promise<AmbientValues>|undefined;
                        // The number of calls to updateAmbientValuesAsync: a request in flight that answers after a newer
                        // call is sent again (its answer may be stale).
                        #ambientValuesCalls: number;
                        // This should not appear here. This will be fixed in a future release.
                        ___a: AmbientValues|undefined;
                        #subscribers: Set<( eventSource: CrisEndpoint ) => void>;
                        #isConnected: boolean;
                        // Current retry delay: 0 until a CommunicationError occurs.
                        #retryDelay: number;
                        // Optional server provided delay (Retry-After) for the next retry.
                        #retryAfter: number|undefined;

                        constructor()
                        {
                            this.ambientValuesOverride = new AmbientValuesOverride();
                            this.#ambientValuesCalls = 0;
                            this.#isConnected = false;
                            this.#subscribers = new Set<() => void>();
                            this.#retryDelay = 0;
                        }

                        /**
                        * Gets or sets the delay in milliseconds before the first retry when the server cannot be reached.
                        * The delay doubles on each failed attempt up to retryMaxDelay. Defaults to 500 ms.
                        **/
                        public retryMinDelay: number = 500;

                        /**
                        * Gets or sets the maximal delay in milliseconds between two retries. Defaults to 30 seconds.
                        **/
                        public retryMaxDelay: number = 30000;

                        /**
                        * Sets a server provided delay (typically from a Retry-After header) for the next retry.
                        * The next retry waits at least this delay (capped by retryMaxDelay).
                        * @param milliseconds The delay in milliseconds.
                        */
                        protected setRetryAfter( milliseconds: number ): void
                        {
                            this.#retryAfter = milliseconds;
                        }

                        /**
                        * Enables ambient values to be overridden.
                        * Sensible ambient values (like the actorId when CK.IO.Auth is used) are checked against
                        * secured contextual values: overriding them will trigger a ValidationError. 
                        **/    
                        public readonly ambientValuesOverride: AmbientValuesOverride;


                        //#region isConnected
                        /** 
                        * Gets whether this HttpEndpointService is connected: the last command sent
                        * has been handled by the server. 
                        **/
                        public get isConnected(): boolean { return this.#isConnected; }

                        /**
                        * Registers a callback function that will be called when isConnected changed.
                        * @param func A callback function.
                        */
                        public addOnIsConnectedChanged( func: ( eventSource: CrisEndpoint ) => void ): void 
                        {
                            if( func ) this.#subscribers.add( func );
                        }

                        /**
                        * Unregister a previously registered callback.
                        * @param func The callback function to remove.
                        * @returns True if the callback has been found and removed, false otherwise.
                        */
                        public removeOnIsConnectedChange( func: ( eventSource: CrisEndpoint ) => void ): boolean {
                            return this.#subscribers.delete( func );
                        }

                        /**
                        * Sets whether this endpoint is connected or not. When setting false, this triggers
                        * an update of the endpoint values that retries (with a backoff) until the server answers
                        * and eventually sets a true isConnected back.
                        * This must be called only when the server cannot be reached: a server that answers
                        * with an error is connected.
                        * @param value Whether the connection must be considered available or not.
                        */
                        protected setIsConnected( value: boolean ): void 
                        {
                            if( this.#isConnected !== value )
                            {
                                this.#isConnected = value;
                                if( !value )
                                {
                                    // A server error ends the update: it is returned to the waiting commands.
                                    this.updateAmbientValuesAsync().catch( () => {} );
                                }
                                this.#subscribers.forEach( func => func( this ) );
                            }
                        }

                        //#endregion

                        /**
                        * Sends a AmbientValuesCollectCommand and waits for its return.
                        * Next commands will wait for the ubiquitous values to be received before being sent.
                        * <para>
                        * While the server cannot be reached (CommunicationError), this retries with an exponential
                        * backoff (see retryMinDelay and retryMaxDelay). When the server answers with an error, this
                        * rejects with the CrisError: the next call (or the next sent command) tries again.
                        * </para>
                        * <para>
                        * The values come from a request sent after this call: the ambient values depend on the
                        * authentication (the actor identifier), and a call follows a change of it (a login, a logout...).
                        * When a request is in flight, its answer may be the one of the previous authentication: this call
                        * shares it, and it is sent again once it answers.
                        * </para>
                        **/
                        public updateAmbientValuesAsync() : Promise<AmbientValues>
                        {
                            ++this.#ambientValuesCalls;
                            if( this.#ambientValuesRequest ) return this.#ambientValuesRequest;
                            this.___a = undefined;
                            return this.#ambientValuesRequest = this.waitForAmbientValuesAsync();
                        }

                        /**
                        * Sends a command and returns an ExecutedCommand with the command's result or a CrisError.
                        * This waits for the ambient values: if they cannot be obtained because the server answered with
                        * an error, the result is an ExecutionError.
                        **/
                        public async sendAsync<T>(command: ICommand<T>): Promise<ExecutedCommand<T>>
                        {
                            // Don't use coalesce here since there may be no ambient values (an empty object is truthy).
                            if( this.___a === undefined )
                            {
                                try
                                {
                                    await this.updateAmbientValuesAsync();
                                }
                                catch( e )
                                {
                                    const inner = e instanceof Error ? e : new Error( `Unhandled error ${e}.` );
                                    const logKey = e instanceof CrisError ? e.logKey : undefined;
                                    return {command, result: new CrisError( command, false, [`Unable to obtain the ambient values: ${inner.message}`], inner, undefined, logKey, false )};
                                }
                            }
                            command.commandModel.applyAmbientValues( command, this );
                            return await this.doSendAsync( command );
                        }

                        /**
                        * Sends a command and returns the command's result or throws a CrisError.
                        **/    
                        public async sendOrThrowAsync<T>( command: ICommand<T> ): Promise<T>
                        {
                            const r = await this.sendAsync( command );
                            if( r.result instanceof CrisError ) throw r.result;
                            return r.result;
                        }

                        /**
                        * Core method to implement. Can use the handleJsonResponse helper to create 
                        * the final ExecutedCommand<T> from a Json object response. 
                        * @param command The command to send.
                        * @returns The resulting ExecutedCommand<T>.
                        */
                        protected abstract doSendAsync<T>(command: ICommand<T>): Promise<ExecutedCommand<T>>;

                        private async waitForAmbientValuesAsync() : Promise<AmbientValues>
                        {
                            try
                            {
                                while(true)
                                {
                                    const calls = this.#ambientValuesCalls;
                                    const e = await this.doSendAsync( new AmbientValuesCollectCommand() );
                                    if( !(e.result instanceof CrisError) )
                                    {
                                        // A call happened while the request was in flight: its answer may be stale.
                                        if( calls !== this.#ambientValuesCalls ) continue;
                                        this.#retryDelay = 0;
                                        this.#ambientValuesRequest = undefined;
                                        this.___a = <AmbientValues>e.result;
                                        this.setIsConnected( true );
                                        return this.___a;
                                    }
                                    if( e.result.errorType !== "CommunicationError" )
                                    {
                                        // The server answered: retrying won't help.
                                        console.error( "Error while getting AmbientValues.", e.result );
                                        throw e.result;
                                    }
                                    this.#retryDelay = this.#retryDelay === 0
                                                        ? this.retryMinDelay
                                                        : Math.min( this.#retryDelay * 2, this.retryMaxDelay );
                                    const delay = Math.max( this.#retryDelay, Math.min( this.#retryAfter ?? 0, this.retryMaxDelay ) );
                                    this.#retryAfter = undefined;
                                    console.error( `Error while getting AmbientValues. Retrying in ${delay} ms.`, e.result );
                                    this.setIsConnected( false );
                                    await new Promise( resolve => setTimeout( resolve, delay ) );
                                }
                            }
                            finally
                            {
                                this.#ambientValuesRequest = undefined;
                            }
                        }
                    """ );
            return crisEndPoint;
        }
    }

}
