using CK.Core;
using CK.Cris.AmbientValues;
using System;

namespace CK.Cris;

/// <summary>
/// Triggers the TypeScript of the Cris commands (this extends the Poco TypeScript export) in the TypeScript clients of the
/// App: the commands, their model and the abstract endpoint that sends them (a transport generates the concrete one, like
/// the <c>HttpCrisEndpoint</c> of CK.TypeScript.Cris.AspNet). It brings the "Cris" client feature
/// (<see cref="CrisClientFeatureDriver"/>): the frontier of each client is the exact set of its Poco types.
/// <para>
/// This class should be static but because of the stupid https://learn.microsoft.com/en-us/dotnet/csharp/misc/cs0718
/// it is not so it can be used as a generic argument.
/// </para>
/// </summary>
[TypeScriptCrisCommandGeneratorEngine]
[AlsoRegisterType<CrisDirectory, CrisClientFeatureDriver, IAmbientValuesCollectCommand>]
public sealed class TypeScriptCrisCommandGenerator
{
}

/// <summary>
/// The engine of <see cref="TypeScriptCrisCommandGenerator"/>: it adds the Cris code generator to the TypeScript clients of
/// the App.
/// </summary>
[AttributeUsage( AttributeTargets.Class, AllowMultiple = false, Inherited = false )]
public sealed class TypeScriptCrisCommandGeneratorEngineAttribute : EngineAttribute
{
    /// <summary>
    /// Initializes a new <see cref="TypeScriptCrisCommandGeneratorEngineAttribute"/>.
    /// </summary>
    public TypeScriptCrisCommandGeneratorEngineAttribute()
        : base( "CK.Setup.TypeScriptCrisCommandGeneratorImpl, CK.TypeScript.Cris.Engine" )
    {
    }
}
