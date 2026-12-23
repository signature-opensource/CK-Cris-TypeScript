using CK.Core;
using System;

namespace CK.Cris.AspNet;

/// <summary>
/// Triggers the HTTP side of the TypeScript of the Cris commands in the TypeScript clients of the App: the route of each
/// command in its model (see <see cref="CrisRouteAttribute{T}"/>) and the <c>HttpCrisEndpoint</c> that posts the commands to
/// the <see cref="CrisAspNetService"/>, with the filter of the client. It brings the TypeScript of the commands
/// (<see cref="TypeScriptCrisCommandGenerator"/>) and the endpoint.
/// <para>
/// This class should be static but because of the stupid https://learn.microsoft.com/en-us/dotnet/csharp/misc/cs0718
/// it is not so it can be used as a generic argument.
/// </para>
/// </summary>
[HttpCrisEndpointGeneratorEngine]
[AlsoRegisterType<TypeScriptCrisCommandGenerator, CrisAspNetService>]
public sealed class HttpCrisEndpointGenerator
{
}

/// <summary>
/// The engine of <see cref="HttpCrisEndpointGenerator"/>: it extends the TypeScript of the commands of the TypeScript
/// clients of the App with the routes and the <c>HttpCrisEndpoint</c>.
/// </summary>
[AttributeUsage( AttributeTargets.Class, AllowMultiple = false, Inherited = false )]
public sealed class HttpCrisEndpointGeneratorEngineAttribute : EngineAttribute
{
    /// <summary>
    /// Initializes a new <see cref="HttpCrisEndpointGeneratorEngineAttribute"/>.
    /// </summary>
    public HttpCrisEndpointGeneratorEngineAttribute()
        : base( "CK.Setup.HttpCrisEndpointGeneratorImpl, CK.TypeScript.Cris.AspNet.Engine" )
    {
    }
}
