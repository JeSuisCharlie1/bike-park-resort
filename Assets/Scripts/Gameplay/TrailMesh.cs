using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Builds a trail's look. On land: packed earth laid on the ground and following its every
    /// facet, pale where the tyres run and dark on its ragged shoulders, with berms on the
    /// outside of its tight turns. Over water: a wooden bridge, its deck of
    /// planks between two rails, standing on piles driven into the bed.
    /// </summary>
    static class TrailMesh
    {
        // How far the earth is closed down into the ground where it stops.
        const float BankDepth = 0.7f;

        // The earth across a station: a foot and a crest for each shoulder, around the trail's own points.
        const int CrossPoints = Trail.ProfilePoints + 2;
        // How far above the ground the trail's edges stand, and the crest of a plain shoulder, in metres.
        const float EdgeHeight = 0.1f;
        const float ShoulderHeight = 0.04f;
        // How far the foot of a shoulder is sunk into the ground: the border of the trail is where the land cuts it.
        const float ShoulderSink = 0.15f;
        // A berm stands on the outside of turns tighter than the first of these, at its full height on turns tighter than the second. One over the turn's radius, in metres.
        const float BermFrom = 1f / 26f;
        const float BermFull = 1f / 10f;
        const float BermHeight = 1.1f;
        // How far a berm's crest leans out and how far its back spreads, for each metre it stands.
        const float BermLean = 0.45f;
        const float BermSpread = 1.5f;
        // Over how many stations a berm fades out towards a bridge or an end of the trail.
        const int BermFade = 3;
        const float NoseLength = 1.1f;
        const float PostWidth = 0.7f;
        const float PostHeight = 3.2f;

        // The bridge. Its deck is a little wider than the trail it carries.
        const float DeckOverhang = 0.3f;
        const float DeckThickness = 0.35f;
        const int PlanksPerStretch = 3;
        // Thicker than a real rail: it has to read from far above, next to riders drawn bigger than life.
        const float RailHeight = 1.3f;
        const float RailThickness = 0.2f;
        const float RailPostThickness = 0.26f;
        const float PileThickness = 0.42f;
        // A rail post and a pile every so many stations.
        const int PostEvery = 2;
        // How far the piles go into the bed, and how far a deck must stand off the ground to need them.
        const float PileFooting = 0.8f;
        const float PileNeeded = 0.3f;

        /// <summary>The whole of a trail's earth, in the swatch given.</summary>
        public static void AddEarth(LowPolyMeshBuilder mesh, Trail trail, Swatch swatch) => AddEarth(mesh, trail, 0, trail.StationCount - 1, swatch, 0f);

        /// <summary>
        /// The earth of a trail from one station to another, wherever a bridge does not carry
        /// it: a pale worn lane down the middle, darker sides, and shoulders of loose soil that
        /// sink into the ground. On the outside of a tight turn the shoulder rises into a berm.
        /// A lift, in metres, draws it all that far above where it lies.
        /// </summary>
        public static void AddEarth(LowPolyMeshBuilder mesh, Trail trail, int from, int to, Swatch swatch, float lift)
        {
            var here = new Vector3[CrossPoints];
            var next = new Vector3[CrossPoints];
            bool laid = false;
            for (int station = from; station < to; station++)
            {
                if (IsDeck(trail, station))
                {
                    laid = false;
                    continue;
                }

                if (laid) (here, next) = (next, here);
                else Cross(trail, station, lift, here, out _, out _);
                Cross(trail, station + 1, lift, next, out float leftBerm, out float rightBerm);
                laid = true;

                for (int strip = 0; strip < CrossPoints - 1; strip++)
                {
                    // Each stretch of each strip gets its own tone: the trail reads as worked earth, not as a ribbon.
                    float grain = Mathf.Repeat((station + strip * 3) * 0.618034f, 1f);
                    mesh.Quad(here[strip], next[strip], next[strip + 1], here[strip + 1], PaletteAtlas.Uv(swatch, Tone(strip, grain, leftBerm, rightBerm)));
                }

                // The trail's own ends are rounded off into the ground; where it stops short of them it is closed straight down.
                if (station == 0) AddNose(mesh, trail, here, 0, 1, swatch);
                else if (station == from || IsDeck(trail, station - 1)) AddCurtain(mesh, here, swatch, lookingBack: true);
                if (station == trail.StationCount - 2) AddNose(mesh, trail, next, trail.StationCount - 1, trail.StationCount - 2, swatch);
                else if (station == to - 1 || IsDeck(trail, station + 1)) AddCurtain(mesh, next, swatch, lookingBack: false);
            }
        }

        /// <summary>
        /// The earth across a station, from left to right: the foot and the crest of the left
        /// shoulder, the trail from edge to edge through its lane, then the right shoulder's
        /// crest and foot. Also tells how much of a berm each shoulder is, from 0 to 1.
        /// </summary>
        static void Cross(Trail trail, int station, float lift, Vector3[] cross, out float leftBerm, out float rightBerm)
        {
            const int Last = Trail.ProfilePoints - 1;
            Vector3 raised = Vector3.up * lift;
            // The lane stands where the riders ride; the edges are halfway down to the ground.
            for (int point = 1; point < Last; point++)
            {
                bool edge = point == 1 || point == Last - 1;
                cross[point + 1] = trail.Profile(station, point) + raised + Vector3.up * (edge ? EdgeHeight : Trail.SurfaceHeight);
            }

            Berms(trail, station, out leftBerm, out rightBerm);
            Shoulder(trail.Profile(station, 1), trail.Profile(station, 0), leftBerm, raised, out cross[1], out cross[0]);
            Shoulder(trail.Profile(station, Last - 1), trail.Profile(station, Last), rightBerm, raised, out cross[CrossPoints - 2], out cross[CrossPoints - 1]);
        }

        /// <summary>
        /// A shoulder of the trail, from the ground under its edge outwards: a crest, then a
        /// foot sunk into the ground. A plain shoulder barely rises; a berm stands up and reaches further out.
        /// </summary>
        static void Shoulder(Vector3 edge, Vector3 outer, float berm, Vector3 raised, out Vector3 crest, out Vector3 foot)
        {
            Vector3 outwards = outer - edge;
            outwards.y = 0f;
            float reach = Mathf.Max(outwards.magnitude, 0.01f);
            outwards /= reach;
            // The ground carries on beyond the shoulder the way it runs under it.
            float slope = (outer.y - edge.y) / reach;

            float height = BermHeight * berm;
            float toCrest = reach * 0.5f + BermLean * height;
            float toFoot = reach + BermSpread * height;
            crest = edge + outwards * toCrest + Vector3.up * (slope * toCrest + Mathf.Max(height, ShoulderHeight)) + raised;
            foot = edge + outwards * toFoot + Vector3.up * (slope * toFoot - ShoulderSink) + raised;
        }

        /// <summary>
        /// How much of a berm each side of a station carries, from 0 to 1: the outside of a
        /// turn, the more so the tighter it is. None next to a bridge or at the very ends of the trail.
        /// </summary>
        static void Berms(Trail trail, int station, out float left, out float right)
        {
            left = 0f;
            right = 0f;
            int last = trail.StationCount - 1;
            float fade = Mathf.Clamp01(Mathf.Min(station, last - station) / (float)BermFade);
            for (int near = 1; near <= BermFade; near++)
            {
                bool bridged = trail.IsBridged(Mathf.Max(station - near, 0)) || trail.IsBridged(Mathf.Min(station + near, last));
                if (bridged) fade = Mathf.Min(fade, (near - 1) / (float)BermFade);
            }

            if (fade <= 0f || trail.IsBridged(station)) return;

            // Positive turns right: the outside of the turn is then on the left.
            float turn = trail.CurvatureAt(trail.DistanceTo(station));
            float berm = fade * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BermFrom, BermFull, Mathf.Abs(turn)));
            if (turn > 0f) left = berm;
            else right = berm;
        }

        /// <summary>The tone of a strip of the trail's earth, strips counted from its left foot.</summary>
        static float Tone(int strip, float grain, float leftBerm, float rightBerm)
        {
            int fromSide = Mathf.Min(strip, CrossPoints - 2 - strip);
            float berm = strip < CrossPoints / 2 ? leftBerm : rightBerm;
            return fromSide switch
            {
                // The back of the shoulder: loose, dark soil.
                0 => 0.02f + 0.14f * grain,
                // Its face: packed by tyres where it is a berm.
                1 => Mathf.Lerp(0.2f, 0.58f, berm) + 0.1f * grain,
                // The sides of the trail.
                2 => 0.42f + 0.16f * grain,
                // The worn lane.
                _ => 0.8f + 0.2f * grain,
            };
        }

        /// <summary>Rounds an end of the trail off into the ground, away from the station before it.</summary>
        static void AddNose(LowPolyMeshBuilder mesh, Trail trail, Vector3[] cross, int end, int inner, Swatch swatch)
        {
            Vector3 away = trail.Centres[end] - trail.Centres[inner];
            away.y = 0f;
            Vector3 middle = cross[CrossPoints / 2];
            Vector3 tip = middle + away.normalized * NoseLength + Vector3.down * (Trail.SurfaceHeight + ShoulderSink);
            for (int strip = 0; strip < CrossPoints - 1; strip++)
            {
                float grain = Mathf.Repeat((end + strip * 5) * 0.618034f, 1f);
                mesh.Facing(cross[strip], cross[strip + 1], tip, Vector3.up, PaletteAtlas.Uv(swatch, Tone(strip, grain, 0f, 0f) * 0.7f));
            }
        }

        /// <summary>Closes the earth straight down where it stops: at a bridge, or where only part of a trail is drawn.</summary>
        static void AddCurtain(LowPolyMeshBuilder mesh, Vector3[] cross, Swatch swatch, bool lookingBack)
        {
            Vector3 down = Vector3.down * (Trail.SurfaceHeight + BankDepth);
            Vector2 uv = PaletteAtlas.Uv(swatch, 0.1f);
            for (int strip = 0; strip < CrossPoints - 1; strip++)
            {
                Vector3 left = cross[strip];
                Vector3 right = cross[strip + 1];
                if (lookingBack) mesh.Quad(left, right, right + down, left + down, uv);
                else mesh.Quad(right, left, left + down, right + down, uv);
            }
        }

        /// <summary>The whole of a trail's bridges, in their own wood.</summary>
        public static void AddBridges(LowPolyMeshBuilder mesh, Trail trail) => AddBridges(mesh, trail, 0, trail.StationCount - 1, null, 0f);

        /// <summary>
        /// The bridges of a trail from one station to another. A ghost swatch draws them all
        /// in that one colour, as something not built yet; a lift draws them that far above
        /// where they stand.
        /// </summary>
        public static void AddBridges(LowPolyMeshBuilder mesh, Trail trail, int from, int to, Swatch? ghost, float lift)
        {
            if (!trail.HasBridge) return;

            Swatch planks = ghost ?? Swatch.Plank;
            Swatch timber = ghost ?? Swatch.Trunk;
            Vector3 raised = Vector3.up * (Trail.SurfaceHeight + lift);
            Vector3 down = Vector3.down * DeckThickness;
            Vector3 railUp = Vector3.up * (RailHeight - RailThickness * 0.5f);
            Vector2 fascia = PaletteAtlas.Uv(timber, 0.55f);
            Vector2 rail = PaletteAtlas.Uv(planks, 0.3f);

            for (int station = from; station < to; station++)
            {
                if (!IsDeck(trail, station)) continue;

                Vector3 out0 = Outwards(trail, station);
                Vector3 out1 = Outwards(trail, station + 1);
                Vector3 left = trail.Left(station) + raised + out0;
                Vector3 right = trail.Right(station) + raised - out0;
                Vector3 nextLeft = trail.Left(station + 1) + raised + out1;
                Vector3 nextRight = trail.Right(station + 1) + raised - out1;

                // Planks laid across, no two the same tone.
                for (int plank = 0; plank < PlanksPerStretch; plank++)
                {
                    float near = plank / (float)PlanksPerStretch;
                    float far = (plank + 1) / (float)PlanksPerStretch;
                    float shade = 0.35f + 0.65f * Mathf.Repeat((station * PlanksPerStretch + plank) * 0.618034f, 1f);
                    mesh.Quad(Vector3.Lerp(left, nextLeft, near), Vector3.Lerp(left, nextLeft, far), Vector3.Lerp(right, nextRight, far), Vector3.Lerp(right, nextRight, near), PaletteAtlas.Uv(planks, shade));
                }

                // The beams the planks lie on, seen from the side.
                mesh.Quad(nextLeft, left, left + down, nextLeft + down, fascia);
                mesh.Quad(right, nextRight, nextRight + down, right + down, fascia);
                if (station == from || !IsDeck(trail, station - 1)) mesh.Quad(left, right, right + down, left + down, fascia);
                if (station == to - 1 || !IsDeck(trail, station + 1)) mesh.Quad(nextRight, nextLeft, nextLeft + down, nextRight + down, fascia);

                mesh.Beam(left + railUp, nextLeft + railUp, RailThickness, RailThickness, rail);
                mesh.Beam(right + railUp, nextRight + railUp, RailThickness, RailThickness, rail);

                if (station % PostEvery == 0) AddSupports(mesh, trail, station, left, right, planks, timber);
                // The last stretch of a bridge ends on a post too.
                if ((station + 1) % PostEvery == 0 && (station == to - 1 || !IsDeck(trail, station + 1))) AddSupports(mesh, trail, station + 1, nextLeft, nextRight, planks, timber);
            }
        }

        /// <summary>A rail post on each side of the deck at a station, and under each a pile down into the bed where the deck stands off it.</summary>
        static void AddSupports(LowPolyMeshBuilder mesh, Trail trail, int station, Vector3 left, Vector3 right, Swatch planks, Swatch timber)
        {
            Vector2 post = PaletteAtlas.Uv(planks, 0.05f);
            mesh.Beam(left, left + Vector3.up * RailHeight, RailPostThickness, RailPostThickness, post);
            mesh.Beam(right, right + Vector3.up * RailHeight, RailPostThickness, RailPostThickness, post);

            Vector2 pile = PaletteAtlas.Uv(timber, 0.15f);
            AddPile(mesh, left, trail.LeftBed(station), pile);
            AddPile(mesh, right, trail.RightBed(station), pile);
        }

        static void AddPile(LowPolyMeshBuilder mesh, Vector3 top, float bed, Vector2 uv)
        {
            if (top.y - bed < PileNeeded) return;
            mesh.Beam(top + Vector3.down * DeckThickness, new Vector3(top.x, bed - PileFooting, top.z), PileThickness, PileThickness, uv);
        }

        /// <summary>Whether the stretch from a station to the next is a bridge's deck.</summary>
        static bool IsDeck(Trail trail, int station)
        {
            return station >= 0 && station < trail.StationCount - 1 && trail.IsBridged(station) && trail.IsBridged(station + 1);
        }

        /// <summary>From the middle of the trail towards its left edge at a station, level, as long as the deck overhangs.</summary>
        static Vector3 Outwards(Trail trail, int station)
        {
            Vector3 across = trail.Left(station) - trail.Right(station);
            across.y = 0f;
            return across.normalized * DeckOverhang;
        }

        /// <summary>A marker post standing on a point of the ground.</summary>
        public static void AddPost(LowPolyMeshBuilder mesh, Vector3 foot)
        {
            float half = PostWidth * 0.5f;
            Vector3 bottom = foot + Vector3.down * BankDepth;
            Vector3 top = foot + Vector3.up * PostHeight;
            // Corners in order around the post, turning left seen from above, so each side faces outwards.
            var corners = new[] { new Vector3(-half, 0f, -half), new Vector3(half, 0f, -half), new Vector3(half, 0f, half), new Vector3(-half, 0f, half) };
            for (int side = 0; side < corners.Length; side++)
            {
                Vector3 from = corners[side];
                Vector3 to = corners[(side + 1) % corners.Length];
                mesh.Quad(top + from, top + to, bottom + to, bottom + from, PaletteAtlas.Uv(Swatch.Marker, side % 2 == 0 ? 0.2f : 0.7f));
            }

            mesh.Quad(top + corners[0], top + corners[3], top + corners[2], top + corners[1], PaletteAtlas.Uv(Swatch.Marker, 1f));
        }
    }
}
