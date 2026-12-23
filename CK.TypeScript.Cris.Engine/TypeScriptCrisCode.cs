using CK.Core;
using CK.Setup.Cris;
using CK.TypeScript.CodeGen;
using System;

namespace CK.Setup;

/// <summary>
/// The TypeScript of the Cris commands of a TypeScript client, a product of the client
/// (<see cref="TypeScriptCrisCommandGeneratorImpl.AddCrisGenerator"/>). A transport of the commands extends it with its
/// events: its engine action takes it with the <see cref="TypeScriptInitializer"/> of the client, so that it subscribes
/// before the code is generated (the TypeScript context is created once every action that takes the initializer has been
/// called).
/// </summary>
public sealed class TypeScriptCrisCode
{
    internal TypeScriptCrisCode( TypeScriptGenContext target, CrisClientFrontier frontier )
    {
        Target = target;
        Frontier = frontier;
    }

    /// <summary>
    /// Gets the TypeScript client.
    /// </summary>
    public TypeScriptGenContext Target { get; }

    /// <summary>
    /// Gets the compiled frontier of the client: its type set is the exact set of the Poco types of the client and its
    /// <see cref="CrisClientFrontier.FilterName"/> is the run time filter that a transport sends.
    /// </summary>
    public CrisClientFrontier Frontier { get; }

    /// <summary>
    /// Raised when the model of a command is generated (the class of its <c>CommandModel</c>, in the file of the command): a
    /// transport adds its members (over HTTP, the route of the command).
    /// </summary>
    public event EventHandler<CrisCommandModelEventArgs>? CommandModelGenerating;

    /// <summary>
    /// Raised once the abstract <c>CrisEndpoint</c> ("CK/Cris/CrisEndpoint.ts") is generated: a transport generates its
    /// endpoint, that extends it.
    /// </summary>
    public event EventHandler<CrisEndpointGeneratedEventArgs>? EndpointGenerated;

    internal void RaiseCommandModelGenerating( CrisCommandModelEventArgs e ) => CommandModelGenerating?.Invoke( this, e );

    internal void RaiseEndpointGenerated( CrisEndpointGeneratedEventArgs e ) => EndpointGenerated?.Invoke( this, e );
}

/// <summary>
/// The arguments of <see cref="TypeScriptCrisCode.CommandModelGenerating"/>.
/// </summary>
public sealed class CrisCommandModelEventArgs : EventMonitoredArgs
{
    internal CrisCommandModelEventArgs( IActivityMonitor monitor, CrisType command, ITSCodePart members )
        : base( monitor )
    {
        Command = command;
        Members = members;
    }

    /// <summary>
    /// Gets the command.
    /// </summary>
    public CrisType Command { get; }

    /// <summary>
    /// Gets the part of the members of the class of the command model, first in its body (it extends <c>CommandModel</c>).
    /// </summary>
    public ITSCodePart Members { get; }
}

/// <summary>
/// The arguments of <see cref="TypeScriptCrisCode.EndpointGenerated"/>.
/// </summary>
public sealed class CrisEndpointGeneratedEventArgs : EventMonitoredArgs
{
    internal CrisEndpointGeneratedEventArgs( IActivityMonitor monitor, TypeScriptContext context, TypeScriptFile modelFile, ITSFileType crisEndpoint )
        : base( monitor )
    {
        Context = context;
        ModelFile = modelFile;
        CrisEndpoint = crisEndpoint;
    }

    /// <summary>
    /// Gets the TypeScript context of the client.
    /// </summary>
    public TypeScriptContext Context { get; }

    /// <summary>
    /// Gets the "CK/Cris/Model.ts" file: <c>ICommand</c>, <c>ExecutedCommand</c>, <c>CrisError</c>. The endpoint of a
    /// transport is in its folder.
    /// </summary>
    public TypeScriptFile ModelFile { get; }

    /// <summary>
    /// Gets the abstract <c>CrisEndpoint</c>: a transport extends it and implements its <c>doSendAsync</c>.
    /// </summary>
    public ITSFileType CrisEndpoint { get; }
}
