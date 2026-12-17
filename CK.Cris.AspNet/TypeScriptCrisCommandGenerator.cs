using CK.Core;
using CK.Cris.AspNet;
using System;

namespace CK.Cris;

/// <summary>
/// Triggers the TypeScript of the Cris commands (this extends the Poco TypeScript export) in the TypeScript clients that
/// have it in their type set: the client posts its commands to the <see cref="CrisAspNetService"/> (its endpoint and its
/// routes, see <see cref="CrisRouteAttribute{T}"/>), that it brings. It also brings the "Cris" client feature
/// (<see cref="CrisClientFeatureDriver"/>): the frontier of each client.
/// <para>
/// This class should be static but because of the stupid https://learn.microsoft.com/en-us/dotnet/csharp/misc/cs0718
/// it is not so it can be used as a generic argument.
/// </para>
/// </summary>
[TypeScriptCrisCommandGeneratorEngine]
[AlsoRegisterType<CrisAspNetService, CrisClientFeatureDriver>]
public sealed class TypeScriptCrisCommandGenerator
{
}

/// <summary>
/// The engine of <see cref="TypeScriptCrisCommandGenerator"/>: it adds the Cris code generator to the TypeScript clients
/// that have it in their type set.
/// </summary>
[AttributeUsage( AttributeTargets.Class, AllowMultiple = false, Inherited = false )]
public sealed class TypeScriptCrisCommandGeneratorEngineAttribute : EngineAttribute
{
    /// <summary>
    /// Initializes a new <see cref="TypeScriptCrisCommandGeneratorEngineAttribute"/>.
    /// </summary>
    public TypeScriptCrisCommandGeneratorEngineAttribute()
        : base( "CK.Setup.TypeScriptCrisCommandGeneratorImpl, CK.Cris.AspNet.Engine" )
    {
    }
}
