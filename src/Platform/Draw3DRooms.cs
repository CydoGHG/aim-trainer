// The rooms of "Clear the rooms": floor, ceiling and upright boxes, without a depth buffer. Cells behind each other are
// drawn from the far end to the player, and the boxes of a cell so that whatever can hide something comes after it.
using System;
using System.Runtime.InteropServices;
using AimTrainer.Core;

namespace AimTrainer.Platform
{
    public sealed unsafe partial class Draw3D
    {
        [StructLayout(LayoutKind.Sequential)]
        struct WallVertex { public float X, Y, Z, Gx, Gy, Kind; }

        const float LowCeiling = 1.7f;          // above the eye: rooms, not halls
        const int WallQuads = 64, MostBoxes = 24;
        // For the shader: 0 floor, 2 ceiling, and these three; walls differ by direction, so that every edge can be seen
        const float SideWall = 3, FrontWall = 4, ClosedDoor = 5;
        readonly WallVertex[] walls = new WallVertex[WallQuads * 4];
        readonly RoomBox[] inCell = new RoomBox[MostBoxes];
        readonly float[] kindOf = new float[MostBoxes];
        readonly bool[] drawn = new bool[MostBoxes];
        QuadStream wallStream;
        int wallQuads;

        /// <summary>
        /// In place of Room: fills the whole view with the rooms around the player, and the enemy if there is one. Call it
        /// after Begin; marks and the like come after it.
        /// </summary>
        public void Rooms(ref LiveWalk w, uint floor, uint wall, uint grid, bool enemy, ref LiveTarget who, uint color, bool outline, uint outlineColor)
        {
            if (wallStream == null)
            {
                wallStream = new QuadStream(sizeof(WallVertex), 1024);
                Gl.Attrib(0, 3, Gl.FLOAT, false, sizeof(WallVertex), 0);
                Gl.Attrib(1, 3, Gl.FLOAT, false, sizeof(WallVertex), 12);
            }
            Gl.UseProgram(roomProgram);
            Gl.Uniform2f(rLens, (float)(1 / tanX), (float)(1 / tanY));
            Uniform(rRight, right);
            Uniform(rUp, up);
            Uniform(rForward, forward);
            Gl.Uniform3f(rEye, (float)w.X, 0, (float)-w.Z);
            Color(rFloor, floor);
            Color(rWall, wall);
            Color(rGrid, grid);
            float k = height / 1080f;
            Gl.Uniform2f(rLine, Math.Max(0.5f, 0.6f * k), 1 / k);
            // The same light on the whole of a wall: brighter in the middle would move along with the player
            Gl.Uniform3f(rCentre, 0, 0, 0);
            Gl.Uniform3f(rHalf, 1e6f, 1e6f, 1e6f);

            // A closed door behind the player and one ahead: nothing beyond them can be seen
            int here = w.Plan.CellAt(w.Z), first = Math.Min(here, w.Shut), last = Math.Min(w.Plan.Cells - 1, Math.Max(here, w.Open + 1));
            int with = enemy ? w.Plan.CellAt(who.Z) : -1;
            double z0 = RoomPlan.Start(first), z1 = RoomPlan.Start(last + 1);
            Flat(z0, z1, FloorY, 0);
            Flat(z0, z1, LowCeiling, 2);
            for (int cell = last; cell > here; cell--) Cell(ref w, cell, cell == with, ref who, color, outline, outlineColor);
            for (int cell = first; cell <= here; cell++) Cell(ref w, cell, cell == with, ref who, color, outline, outlineColor);
            FlushWalls();
        }

        void Cell(ref LiveWalk w, int cell, bool enemy, ref LiveTarget who, uint color, bool outline, uint outlineColor)
        {
            RoomBox[] l = w.Plan.Boxes(cell);
            int n = 0, body = -1;
            for (int i = 0; i < l.Length && n < MostBoxes - 2; i++) { inCell[n] = l[i]; kindOf[n++] = FrontWall; }
            if (cell > 0 && cell <= w.Plan.Count && !RoomPlan.IsOpen(cell - 1, w.Shut, w.Open)) { inCell[n] = RoomPlan.Door(cell - 1); kindOf[n++] = ClosedDoor; }
            if (enemy) { body = n; inCell[n++] = new RoomBox(who.X - 0.3, who.X + 0.3, who.Z - 0.3, who.Z + 0.3); }
            for (int i = 0; i < n; i++) drawn[i] = false;
            for (int done = 0; done < n; done++)
            {
                // Next is one that hides none of the others that are left
                int next = -1;
                for (int i = 0; i < n && next < 0; i++)
                {
                    if (drawn[i]) continue;
                    bool free = true;
                    for (int j = 0; j < n && free; j++) free = j == i || drawn[j] || !Hides(ref inCell[i], ref inCell[j], w.X, w.Z);
                    if (free) next = i;
                }
                if (next < 0) for (int i = 0; i < n && next < 0; i++) if (!drawn[i]) next = i;
                drawn[next] = true;
                if (next != body) { Box(ref inCell[next], kindOf[next], w.X, w.Z); continue; }
                FlushWalls();
                Body(who.Yaw, who.Pitch, who.RadiusDeg, color, outline, outlineColor, who.Tall);
                Target(who.Shape, who.Yaw, who.Pitch, who.RadiusDeg, color, outline, outlineColor);
                Flush(targets, targetQuads);
                targetQuads = 0;
                Gl.UseProgram(roomProgram);
            }
        }

        /// <summary>a can be in front of b, seen from here: no line between them has the eye on the side of b.</summary>
        internal static bool Hides(ref RoomBox a, ref RoomBox b, double x, double z)
        {
            const double e = 1e-9;
            if (a.X1 <= b.X0 + e && x >= a.X1) return false;
            if (b.X1 <= a.X0 + e && x <= a.X0) return false;
            if (a.Z1 <= b.Z0 + e && z >= a.Z1) return false;
            if (b.Z1 <= a.Z0 + e && z <= a.Z0) return false;
            return true;
        }

        /// <summary>The sides that face the player, at most two.</summary>
        void Box(ref RoomBox b, float kind, double x, double z)
        {
            if (x < b.X0) Side(b.X0, b.Z0, b.X0, b.Z1, kind);
            if (x > b.X1) Side(b.X1, b.Z0, b.X1, b.Z1, kind);
            if (z < b.Z0) Side(b.X0, b.Z0, b.X1, b.Z0, kind);
            if (z > b.Z1) Side(b.X0, b.Z1, b.X1, b.Z1, kind);
        }

        void Side(double xa, double za, double xb, double zb, float kind)
        {
            bool along = xa == xb;
            if (along && kind == FrontWall) kind = SideWall;
            float a = (float)(along ? za : xa), b = (float)(along ? zb : xb), high = LowCeiling - FloorY;
            Corner((float)xa, FloorY, (float)-za, a, 0, kind);
            Corner((float)xa, LowCeiling, (float)-za, a, high, kind);
            Corner((float)xb, LowCeiling, (float)-zb, b, high, kind);
            Corner((float)xb, FloorY, (float)-zb, b, 0, kind);
            Next();
        }

        void Flat(double z0, double z1, float y, float kind)
        {
            const float side = (float)RoomPlan.Half;
            Corner(-side, y, (float)-z0, -side, (float)z0, kind);
            Corner(side, y, (float)-z0, side, (float)z0, kind);
            Corner(side, y, (float)-z1, side, (float)z1, kind);
            Corner(-side, y, (float)-z1, -side, (float)z1, kind);
            Next();
        }

        int corner;
        void Corner(float x, float y, float z, float gx, float gy, float kind)
        {
            WallVertex v;
            v.X = x; v.Y = y; v.Z = z; v.Gx = gx; v.Gy = gy; v.Kind = kind;
            walls[wallQuads * 4 + corner++] = v;
        }

        void Next()
        {
            corner = 0;
            if (++wallQuads == WallQuads) FlushWalls();
        }

        void FlushWalls()
        {
            if (wallQuads > 0) fixed (WallVertex* p = walls) wallStream.Draw(p, wallQuads);
            wallQuads = 0;
        }
    }
}
