// Throwaway benchmark for the space flight prototype: does Box3D load, how fast does it step,
// how do two worlds share the machine, and how precise is it far from the origin.
using System.Diagnostics;
using Box3D;
using static Box3D.Box3D;

unsafe
{
    Console.WriteLine($"Box3D loaded on {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}, {Environment.ProcessorCount} logical cores");

    foreach (int workers in new[] { 1, 4 })
    {
        foreach (int count in new[] { 100, 1000, 3000 })
        {
            var world = new Field(count, workers, seed: 1);
            (double mean, double p99) = world.Time(steps: 300);
            Console.WriteLine($"asteroids {count,5}  workers {workers}  {mean,7:F3} ms/step  p99 {p99,7:F3} ms  contacts {world.Contacts}");
            world.Dispose();
        }
    }

    // Two systems at once: two worlds of 1000 bodies, stepped one after the other and then on two threads.
    {
        var a = new Field(1000, 1, seed: 2);
        var b = new Field(1000, 1, seed: 3);
        a.Time(60);
        b.Time(60);
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 300; i++)
        {
            a.Step();
            b.Step();
        }
        double serial = watch.Elapsed.TotalMilliseconds / 300;
        watch.Restart();
        for (int i = 0; i < 300; i++)
        {
            Parallel.Invoke(a.Step, b.Step);
        }
        double parallel = watch.Elapsed.TotalMilliseconds / 300;
        Console.WriteLine($"two worlds x 1000: serial {serial:F3} ms/tick, on two threads {parallel:F3} ms/tick");
        a.Dispose();
        b.Dispose();
    }

    // Precision: a 1 m sphere drifting at 0.5 m/s, far from the origin; how far it strays from a straight line.
    foreach (float distance in new[] { 0f, 1e3f, 1e4f, 1e5f, 1e6f, 1e7f })
    {
        b3WorldDef def = b3DefaultWorldDef();
        def.gravity = new b3Vec3 { x = 0, y = 0, z = 0 };
        b3WorldId world = b3CreateWorld(&def);
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3BodyType.b3_dynamicBody;
        bodyDef.position = new b3Vec3 { x = distance, y = 0, z = 0 };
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
        Console.WriteLine($"drift at {distance,10:G3} m: worst error {worst:G3} m after 10 s (float spacing there {MathF.BitIncrement(Math.Max(distance, 1f)) - Math.Max(distance, 1f):G3} m)");
        b3DestroyWorld(world);
    }
}

/// <summary>A cube of space with random convex rocks drifting and colliding, zero gravity.</summary>
unsafe sealed class Field : IDisposable
{
    private readonly b3WorldId _world;

    public Field(int count, int workers, int seed)
    {
        var random = new Random(seed);
        b3WorldDef def = b3DefaultWorldDef();
        def.gravity = new b3Vec3 { x = 0, y = 0, z = 0 };
        def.workerCount = (uint)workers;
        _world = b3CreateWorld(&def);
        float side = MathF.Cbrt(count) * 12f;
        var points = stackalloc b3Vec3[24];
        for (int i = 0; i < count; i++)
        {
            float radius = 1.5f + random.NextSingle() * 3f;
            for (int p = 0; p < 24; p++)
            {
                Vector(random, out float x, out float y, out float z);
                float r = radius * (0.7f + random.NextSingle() * 0.3f);
                points[p] = new b3Vec3 { x = x * r, y = y * r, z = z * r };
            }
            b3HullData* hull = b3CreateHull(points, 24, 24);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3BodyType.b3_dynamicBody;
            bodyDef.position = new b3Vec3 { x = random.NextSingle() * side, y = random.NextSingle() * side, z = random.NextSingle() * side };
            Vector(random, out float vx, out float vy, out float vz);
            bodyDef.linearVelocity = new b3Vec3 { x = vx * 3, y = vy * 3, z = vz * 3 };
            Vector(random, out float wx, out float wy, out float wz);
            bodyDef.angularVelocity = new b3Vec3 { x = wx, y = wy, z = wz };
            b3BodyId body = b3CreateBody(_world, &bodyDef);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 2.5f;
            b3CreateHullShape(body, &shapeDef, hull);
            b3DestroyHull(hull);
        }
        // Walls so the field stays dense and keeps colliding.
        b3BodyDef wallDef = b3DefaultBodyDef();
        b3BodyId walls = b3CreateBody(_world, &wallDef);
        b3ShapeDef wallShape = b3DefaultShapeDef();
        float h = side / 2;
        foreach ((float x, float y, float z, float hx, float hy, float hz) in new[]
        {
            (h, -1f, h, h, 1f, h), (h, side + 1, h, h, 1f, h),
            (-1f, h, h, 1f, h, h), (side + 1, h, h, 1f, h, h),
            (h, h, -1f, h, h, 1f), (h, h, side + 1, h, h, 1f),
        })
        {
            b3BoxHull box = b3MakeOffsetBoxHull(hx, hy, hz, new b3Vec3 { x = x, y = y, z = z });
            b3CreateHullShape(walls, &wallShape, &box.@base);
        }
    }

    private static void Vector(Random random, out float x, out float y, out float z)
    {
        do
        {
            x = random.NextSingle() * 2 - 1;
            y = random.NextSingle() * 2 - 1;
            z = random.NextSingle() * 2 - 1;
        }
        while (x * x + y * y + z * z is > 1f or < 0.01f);
        float length = MathF.Sqrt(x * x + y * y + z * z);
        x /= length;
        y /= length;
        z /= length;
    }

    public int Contacts => b3World_GetCounters(_world).contactCount;

    public void Step()
    {
        b3World_Step(_world, 1f / 30f, 4);
    }

    public (double Mean, double P99) Time(int steps)
    {
        for (int i = 0; i < 30; i++)
        {
            Step();
        }
        var times = new double[steps];
        var watch = new Stopwatch();
        for (int i = 0; i < steps; i++)
        {
            watch.Restart();
            Step();
            times[i] = watch.Elapsed.TotalMilliseconds;
        }
        Array.Sort(times);
        return (times.Average(), times[(int)(steps * 0.99)]);
    }

    public void Dispose()
    {
        b3DestroyWorld(_world);
    }
}
