// Throwaway: the double-precision Box3D build, for the same drift test and a speed comparison.
using System.Diagnostics;
using Box3D;
using static Box3D.Box3D;

unsafe
{
    foreach (double distance in new[] { 0.0, 1e3, 1e5, 1e7, 1e9, 1e11 })
    {
        b3WorldDef def = b3DefaultWorldDef();
        def.gravity = new b3Vec3 { x = 0, y = 0, z = 0 };
        b3WorldId world = b3CreateWorldDoublePrecision(&def);
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3BodyType.b3_dynamicBody;
        bodyDef.position = new b3Pos { x = distance, y = 0, z = 0 };
        bodyDef.linearVelocity = new b3Vec3 { x = 0.5f, y = 0, z = 0 };
        b3BodyId body = b3CreateBody(world, &bodyDef);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3Sphere sphere = new() { radius = 0.5f };
        b3CreateSphereShape(body, &shapeDef, &sphere);
        double worst = 0;
        for (int i = 1; i <= 300; i++)
        {
            b3World_Step(world, 1f / 30f, 4);
            double expected = distance + 0.5 * i / 30.0;
            worst = Math.Max(worst, Math.Abs(b3Body_GetPosition(body).x - expected));
        }
        Console.WriteLine($"double drift at {distance,10:G3} m: worst error {worst:G3} m after 10 s");
        b3DestroyWorld(world);
    }

    // Two spheres colliding head on, 1e9 m out: does contact still work there?
    {
        b3WorldDef def = b3DefaultWorldDef();
        def.gravity = new b3Vec3 { x = 0, y = 0, z = 0 };
        b3WorldId world = b3CreateWorldDoublePrecision(&def);
        b3BodyId[] bodies = new b3BodyId[2];
        for (int k = 0; k < 2; k++)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3BodyType.b3_dynamicBody;
            bodyDef.position = new b3Pos { x = 1e9 + (k == 0 ? -3 : 3), y = 0, z = 0 };
            bodyDef.linearVelocity = new b3Vec3 { x = k == 0 ? 2 : -2, y = 0, z = 0 };
            bodies[k] = b3CreateBody(world, &bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3Sphere sphere = new() { radius = 0.5f };
            b3CreateSphereShape(bodies[k], &shapeDef, &sphere);
        }
        for (int i = 0; i < 90; i++)
        {
            b3World_Step(world, 1f / 30f, 4);
        }
        Console.WriteLine($"head-on at 1e9 m after 3 s: velocities {b3Body_GetLinearVelocity(bodies[0]).x:F2} and {b3Body_GetLinearVelocity(bodies[1]).x:F2} (they bounced if the signs flipped)");
        b3DestroyWorld(world);
    }
}
