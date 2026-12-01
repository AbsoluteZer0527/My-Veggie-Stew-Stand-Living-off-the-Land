using System;

static class ForestSpawnGeometryChecks
{
    public static void Run()
    {
        var tiles = new int[9, 9];
        for (int x = 0; x < 9; x++)
        for (int z = 0; z < 9; z++) tiles[x, z] = 1;
        tiles[4, 4] = 0;
        Expect(!Clear(tiles, 0, 0, 0.5f), "Never spawn inside a solid tile.");
        Expect(!Clear(tiles, 4, 0, 2.5f), "Distance is measured from the wall edge, not its center.");
        Expect(Clear(tiles, 5, 0, 2.5f), "A creature with enough clearance should be accepted.");
        Expect(!Clear(tiles, 3, 3, 1.5f), "Diagonal corners need circular clearance too.");
        Expect(Clear(tiles, 3.2f, 3.2f, 1.5f), "A point just beyond the corner clearance is safe.");
        Expect(!Clear(tiles, 5, 0, 3.5f), "Larger sprites need more space than smaller sprites.");
        Expect(!Clear(tiles, 16, 0, 3), "Do not allow a spawn footprint outside the map.");

        // The actual 61x61 forest's five-tile main room; the goat is eleven units ahead of the entrance.
        var mainRoom = new int[61, 61];
        for (int x = 28; x <= 32; x++)
        for (int z = 1; z <= 5; z++) mainRoom[x, z] = 1;
        float goatRadius = 1032f / 100f * 0.5f * 0.14f * 2.5f;
        Expect(Clear(mainRoom, 0, -104, goatRadius + 2.5f), "The preferred goat point must fit inside the main room with wall art clearance.");
        Expect(!Clear(mainRoom, 8, -104, goatRadius + 2.5f), "The goat must not spawn beside the side-wall paintings.");
        Expect(ForestSpawnGeometry.SegmentDistanceSquared(0, -110, 0, -115, 0, -104) == 0,
            "The entire approach from the entrance must stay clear of trees.");
        Expect(ForestSpawnGeometry.SegmentDistanceSquared(5, -110, 0, -115, 0, -104) == 25,
            "The clearing must extend to both sides of the approach.");
        Expect(ForestSpawnGeometry.SegmentDistanceSquared(0, -100, 0, -115, 0, -104) == 16,
            "Keep a clearing beyond the goat as well as along the approach.");
        Expect(ForestSpawnGeometry.SegmentDistanceSquared(3, 4, 0, 0, 0, 0) == 25,
            "A zero-length approach must still reserve a circular clearing.");
        Console.WriteLine("PASS: 13 forest spawn geometry checks (walls, corners, sprite sizes, main room, and approach clearing)");
    }

    static bool Clear(int[,] map, float x, float z, float radius) => ForestSpawnGeometry.ClearsWalls(map, 0, 4, x, z, radius);
    static void Expect(bool condition, string message) { if (!condition) throw new Exception(message); }
}
