using CK.Core;
using System;

namespace CK.Cris.AspNet;

/// <summary>
/// Binds <see cref="CrisAspNetService"/> to its engine: its implementation
/// (CK.Setup.Cris.CrisAspNetServiceEngineAttributeImpl in CK.Cris.AspNet.Engine) computes the routes of the commands
/// of every App that contains the decorated type (see <see cref="CrisRouteAttribute"/>) and generates them on the
/// commands (<see cref="CrisAspNetService.ICrisRouteImpl"/>).
/// </summary>
[AttributeUsage( AttributeTargets.Class, AllowMultiple = false, Inherited = false )]
public sealed class CrisAspNetServiceEngineAttribute : EngineAttribute
{
    /// <summary>
    /// Initializes a new <see cref="CrisAspNetServiceEngineAttribute"/>.
    /// </summary>
    public CrisAspNetServiceEngineAttribute()
        : base( "CK.Setup.Cris.CrisAspNetServiceEngineAttributeImpl, CK.Cris.AspNet.Engine" )
    {
    }
}
