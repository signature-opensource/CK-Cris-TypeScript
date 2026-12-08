using CK.CodeGen;
using CK.Core;
using CK.Cris;
using CK.Cris.AspNet;
using CK.Engine.ReaDI;
using CK.TypeCache;
using System.Linq;

namespace CK.Setup.Cris;

/// <summary>
/// The engine of <see cref="CrisAspNetService"/> (through its <see cref="CrisAspNetServiceEngineAttribute"/>), in every
/// App that contains it: computes the routes of the commands (<see cref="CrisRoutes"/>), gives them to the TypeScript
/// generator (<see cref="LegacyServices"/>), sets them in the description of the commands (<see cref="CrisDescription"/>)
/// and generates the <see cref="CrisAspNetService.ICrisRouteImpl"/> on the commands.
/// </summary>
[ReaDI]
sealed class CrisAspNetServiceEngineAttributeImpl : EngineAttributeImpl<ICachedType, CrisAspNetServiceEngineAttribute>
{
    /// <summary>
    /// Computes the routes of the commands from the <see cref="CrisRouteAttribute"/> of the types of the App (the
    /// purely unified App never has the <see cref="CrisAspNetService"/>, a singleton).
    /// </summary>
    [ReaDI]
    public CrisRoutes? CreateRoutes( IActivityMonitor monitor, AppGenContext app, ICrisDirectoryServiceEngine directory )
    {
        return CrisRoutes.Create( monitor, app.Group.ConfiguredTypes.AllTypes.Select( t => t.Type ), directory );
    }

    /// <summary>
    /// Sets the <c>"Route"</c> of each command in the description of the App: always written, the default one is
    /// <see cref="CrisAspNetService.DefaultRoute"/> (no route means "no HTTP": an App without this service).
    /// </summary>
    [ReaDI]
    public void Describe( AppGenContext app, ICrisDirectoryServiceEngine directory, CrisRoutes routes, CrisDescription description )
    {
        foreach( var e in directory.CrisTypes )
        {
            if( e.Kind is not (CrisPocoKind.Command or CrisPocoKind.CommandWithResult) ) continue;
            description.Get( e )["Route"] = routes.Find( e ) ?? CrisAspNetService.DefaultRoute.Value;
        }
    }

    /// <summary>
    /// The TypeScript generator (a legacy code generator) takes the routes from its services.
    /// </summary>
    [ReaDI]
    public void Publish( AppGenContext app, CrisRoutes routes, LegacyServices services ) => services.Add( routes );

    /// <summary>
    /// Generates the <see cref="CrisAspNetService.ICrisRouteImpl"/> on the Poco classes of the commands, with their
    /// declared route.
    /// </summary>
    [ReaDI]
    public void Emit( IActivityMonitor monitor,
                      AppGenContext app,
                      ICrisDirectoryServiceEngine directory,
                      CrisRoutes routes,
                      LegacyEngineMap map,
                      LegacyAppCode legacy )
    {
        foreach( var e in directory.CrisTypes )
        {
            if( e.Kind is not (CrisPocoKind.Command or CrisPocoKind.CommandWithResult) ) continue;
            var pocoType = app.Code.Global.FindOrCreateAutoImplementedClass( monitor, map.PocoStubs.GetPocoClass( e.CrisPocoType ) );
            pocoType.Definition.BaseTypes.Add( new ExtendedTypeName( "CK.Cris.AspNet.CrisAspNetService.ICrisRouteImpl" ) );
            if( routes.Find( e ) is string route )
            {
                pocoType.Append( "string? CK.Cris.AspNet.CrisAspNetService.ICrisRouteImpl.CrisRoute => " ).AppendSourceString( route ).Append( ";" ).NewLine();
            }
        }
    }
}
