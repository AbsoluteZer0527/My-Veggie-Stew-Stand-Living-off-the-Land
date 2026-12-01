using System;

// Shared by spawning and the geometry checks; distances are in world units on the ground plane.
public static class ForestSpawnGeometry
{
    public static bool ClearsWalls(int[,] tiles, int wall, float tileSize, float x, float z, float radius)
    {
        int width = tiles.GetLength(0), height = tiles.GetLength(1);
        float tx = x / tileSize + width / 2, tz = z / tileSize + height / 2;
        float reach = radius / tileSize + 0.5f;
        int minX = (int)Math.Ceiling(tx - reach), maxX = (int)Math.Floor(tx + reach);
        int minZ = (int)Math.Ceiling(tz - reach), maxZ = (int)Math.Floor(tz + reach);
        if (minX < 0 || minZ < 0 || maxX >= width || maxZ >= height) return false;
        for (int ix = minX; ix <= maxX; ix++)
        for (int iz = minZ; iz <= maxZ; iz++)
        {
            if (tiles[ix, iz] != wall) continue;
            float dx = Math.Max(0f, Math.Abs(tx - ix) * tileSize - tileSize * 0.5f);
            float dz = Math.Max(0f, Math.Abs(tz - iz) * tileSize - tileSize * 0.5f);
            if (dx * dx + dz * dz <= radius * radius) return false;
        }
        return true;
    }

    public static float SegmentDistanceSquared(float x, float z, float ax, float az, float bx, float bz)
    {
        float dx = bx - ax, dz = bz - az;
        float lengthSquared = dx * dx + dz * dz;
        float t = lengthSquared > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / lengthSquared)) : 0f;
        float rx = x - (ax + t * dx), rz = z - (az + t * dz);
        return rx * rx + rz * rz;
    }
}
