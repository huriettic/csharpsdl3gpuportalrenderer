using System.Numerics;

[Serializable]
public struct Sector
{
    public float floorHeight;
    public float ceilingHeight;
    public int vertexStartIndex;
    public int vertexCount;
    public int wallTypesIndexStart;
    public int wallTypesCount;
};

[Serializable]
public struct StartSector
{
    public Vector2 location;
    public float angle;
    public int sector;
};

[Serializable]
public struct MathematicalPlane
{
    public Vector3 normal;
    public float distance;
};

[Serializable]
public struct StartPosition
{
    public Vector3 playerStart;
    public int sectorId;
};

[Serializable]
public struct PortalMeta
{
    public int edgeStartIndex;
    public int edgeCount;

    public int connectedSectorId;
    public int sectorId;

    public int plane;
    public int portalId;
};

[Serializable]
public struct SectorMeta
{
    public int portalStartIndex;
    public int portalCount;
    public int rectangle;
    public int sectorId;
};

[Serializable]
public struct PlaneMeta
{
    public int planeStartIndex;
    public int planeCount;
};

[Serializable]
public struct EdgeVertex
{
    public Vector4 c;
    public bool b;
};

[Serializable]
public struct Vertex
{
    public Vector3 v;
    public Vector3 t;
    public Vector3 n;
};

[Serializable]
public struct MeshMeta
{
    public int verticesStartIndex;
    public int verticesCount;

    public int indicesStartIndex;
    public int indicesCount;

    public int triangles;
    public int sectorId;
};

public static class LevelFunctions
{
    public static Vector3 CalculateSunDirection(float pitchDegrees, float yawDegrees)
    {
        float pitchRad = pitchDegrees * MathF.PI / 180.0f;
        float yawRad = yawDegrees * MathF.PI / 180.0f;

        float x = -MathF.Cos(pitchRad) * MathF.Sin(yawRad);
        float y = MathF.Sin(pitchRad);
        float z = MathF.Cos(pitchRad) * MathF.Cos(yawRad);

        return Vector3.Normalize(new Vector3(x, y, z));
    }

    public static void GetPortals(SectorMeta ASector, List<List<SectorMeta>> ListOfSectorLists, Vector4[] ArrayOfRectangles, int[] visibleSectors, List<PortalMeta> portals, float planeDistance, List<MathematicalPlane> planes, List<SectorMeta> sectors, List<SectorMeta> contact, List<Vector3> OutEdgeVertices, Vector3 CamPosition, Matrix4x4 CamViewProj, List<Vector3> edges, List<int> lines, EdgeVertex[] processBuffer, EdgeVertex[] temporaryBuffer)
    {
        int input = 0;
        int output = 1;

        ListOfSectorLists[input].Clear();
        ListOfSectorLists[output].Clear();

        ArrayOfRectangles[(ASector.sectorId * 32) + ASector.rectangle] = new Vector4(-1.0f, -1.0f, 1.0f, 1.0f);

        visibleSectors[ASector.sectorId] += 1;

        ListOfSectorLists[input].Add(ASector);

        for (int a = 0; a < 4096; a++)
        {
            if (a % 2 == 0)
            {
                input = 0;
                output = 1;
            }
            else
            {
                input = 1;
                output = 0;
            }

            ListOfSectorLists[output].Clear();

            if (ListOfSectorLists[input].Count == 0)
            {
                break;
            }

            for (int b = 0; b < ListOfSectorLists[input].Count; b++)
            {
                SectorMeta sector = ListOfSectorLists[input][b];

                Vector4 rectangleIn = ArrayOfRectangles[(sector.sectorId * 32) + sector.rectangle];

                for (int c = sector.portalStartIndex; c < sector.portalStartIndex + sector.portalCount; c++)
                {
                    PortalMeta polygon = portals[c];

                    planeDistance = GetPlaneSignedDistanceToPoint(planes[polygon.plane], CamPosition);

                    if (planeDistance <= 0)
                    {
                        continue;
                    }

                    int connectedsector = polygon.connectedSectorId;

                    SectorMeta sectorpolygon = sectors[connectedsector];

                    int nextcount = visibleSectors[connectedsector];

                    int connectedstart = sectorpolygon.portalStartIndex;

                    int connectedcount = sectorpolygon.portalCount;

                    Vector4 rectangleOut;

                    if (sector.sectorId == ASector.sectorId && SectorsContains(sectorpolygon.sectorId, contact))
                    {
                        rectangleOut = rectangleIn;
                    }
                    else
                    {
                        rectangleOut = MakeRectangleWithEdges(rectangleIn, polygon, OutEdgeVertices, CamViewProj, edges, lines, processBuffer, temporaryBuffer);

                        if (OutEdgeVertices.Count < 6 || OutEdgeVertices.Count % 2 == 1)
                        {
                            continue;
                        }

                        if (DegenerateRectangle(rectangleOut))
                        {
                            continue;
                        }
                    }

                    int baseIndex = connectedsector * 32;
                    bool handledByExisting = false;
                    int targetSlot = -1;

                    for (int i = 0; i < nextcount; i++)
                    {
                        Vector4 existing = ArrayOfRectangles[baseIndex + i];

                        if (RectangleContains(existing, rectangleOut))
                        {
                            handledByExisting = true;
                            break;
                        }

                        if (RectangleContains(rectangleOut, existing))
                        {
                            ArrayOfRectangles[baseIndex + i] = rectangleOut;
                            targetSlot = i;
                            handledByExisting = true;
                            break;
                        }

                        if (CanMergeRectangles(existing, rectangleOut, out Vector4 merged))
                        {
                            ArrayOfRectangles[baseIndex + i] = merged;
                            targetSlot = i;
                            handledByExisting = true;
                            break;
                        }
                    }

                    if (handledByExisting)
                    {
                        if (targetSlot != -1)
                        {
                            SectorMeta ExpandedSector = new SectorMeta
                            {
                                portalStartIndex = connectedstart,
                                portalCount = connectedcount,
                                rectangle = targetSlot,
                                sectorId = connectedsector
                            };

                            ListOfSectorLists[output].Add(ExpandedSector);
                        }

                        continue;
                    }

                    if (nextcount >= 32)
                    {
                        continue;
                    }

                    ArrayOfRectangles[baseIndex + nextcount] = rectangleOut;

                    visibleSectors[connectedsector] = nextcount + 1;

                    SectorMeta VisibleSector = new SectorMeta
                    {
                        portalStartIndex = connectedstart,
                        portalCount = connectedcount,
                        rectangle = nextcount,
                        sectorId = connectedsector
                    };

                    ListOfSectorLists[output].Add(VisibleSector);
                }
            }
        }
    }

    private static bool RectangleContains(Vector4 outer, Vector4 inner, float eps = 1e-5f)
    {
        return outer.X <= inner.X + eps &&
               outer.Y <= inner.Y + eps &&
               outer.Z >= inner.Z - eps &&
               outer.W >= inner.W - eps;
    }

    private static bool CanMergeRectangles(Vector4 a, Vector4 b, out Vector4 merged, float eps = 1e-5f)
    {
        merged = default;

        bool sameY = MathF.Abs(a.Y - b.Y) <= eps && MathF.Abs(a.W - b.W) <= eps;
        bool overlapOrContactX = a.X <= b.Z + eps && b.X <= a.Z + eps;

        if (sameY && overlapOrContactX)
        {
            merged = new Vector4(
                MathF.Min(a.X, b.X),
                MathF.Min(a.Y, b.Y),
                MathF.Max(a.Z, b.Z),
                MathF.Max(a.W, b.W)
            );
            return true;
        }

        bool sameX = MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Z - b.Z) <= eps;
        bool overlapOrContactY = a.Y <= b.W + eps && b.Y <= a.W + eps;

        if (sameX && overlapOrContactY)
        {
            merged = new Vector4(
                MathF.Min(a.X, b.X),
                MathF.Min(a.Y, b.Y),
                MathF.Max(a.Z, b.Z),
                MathF.Max(a.W, b.W)
            );
            return true;
        }

        return false;
    }

    public static bool DegenerateRectangle(Vector4 r)
    {
        return r.X >= r.Z || r.Y >= r.W || (r.Z - r.X) < 0.001f || (r.W - r.Y) < 0.001f;
    }

    public static bool CheckRadius(PlaneMeta contains, Vector3 campoint, List<MathematicalPlane> planes)
    {
        for (int i = contains.planeStartIndex; i < contains.planeStartIndex + contains.planeCount; i++)
        {
            if (GetPlaneSignedDistanceToPoint(planes[i], campoint) < -0.6f)
            {
                return false;
            }
        }
        return true;
    }

    public static bool CheckSector(PlaneMeta contains, Vector3 campoint, List<MathematicalPlane> planes)
    {
        for (int i = contains.planeStartIndex; i < contains.planeStartIndex + contains.planeCount; i++)
        {
            if (GetPlaneSignedDistanceToPoint(planes[i], campoint) < 0)
            {
                return false;
            }
        }
        return true;
    }

    public static bool SectorsContains(int sectorID, List<SectorMeta> Sectors)
    {
        for (int i = 0; i < Sectors.Count; i++)
        {
            if (Sectors[i].sectorId == sectorID)
            {
                return true;
            }
        }
        return false;
    }

    public static SectorMeta GetSectors(SectorMeta ASector, List<PlaneMeta> contains, List<SectorMeta> contactSectors, List<List<SectorMeta>> ListOfSectorLists, int[] contactingSectors, List<PortalMeta> portals, List<SectorMeta> sectors, Vector3 CamPosition, bool radius, bool check, List<MathematicalPlane> planes)
    {
        SectorMeta CurrentSector = ASector;

        int input = 0;
        int output = 1;

        contactSectors.Clear();

        ListOfSectorLists[input].Clear();
        ListOfSectorLists[output].Clear();

        ListOfSectorLists[input].Add(ASector);

        for (int b = 0; b < 4096; b++)
        {
            if (b % 2 == 0)
            {
                input = 0;
                output = 1;
            }
            else
            {
                input = 1;
                output = 0;
            }

            ListOfSectorLists[output].Clear();

            if (ListOfSectorLists[input].Count == 0)
            {
                break;
            }

            for (int c = 0; c < ListOfSectorLists[input].Count; c++)
            {
                SectorMeta sector = ListOfSectorLists[input][c];

                PlaneMeta planeSector = contains[sector.sectorId];

                contactSectors.Add(sector);

                contactingSectors[sector.sectorId] += 1;

                for (int d = sector.portalStartIndex; d < sector.portalStartIndex + sector.portalCount; d++)
                {
                    int connectedsector = portals[d].connectedSectorId;

                    SectorMeta portalsector = sectors[connectedsector];

                    PlaneMeta portalplane = contains[connectedsector];

                    if (SectorsContains(portalsector.sectorId, contactSectors))
                    {
                        continue;
                    }

                    radius = CheckRadius(portalplane, CamPosition, planes);

                    if (radius)
                    {
                        ListOfSectorLists[output].Add(portalsector);
                    }
                }

                check = CheckSector(planeSector, CamPosition, planes);

                if (check)
                {
                    CurrentSector = sector;
                }
            }
        }

        return CurrentSector;
    }

    //“from Real-Time Collision Detection by Christer Ericson, published by Morgan Kaufmann Publishers, © 2005 Elsevier Inc”.

    public static float TestSphereTriangle(Vector3 s, Vector3 a, Vector3 b, Vector3 c, float radius, ref Vector3 p, ref Vector3 v)
    {
        // Find point P on triangle ABC closest to sphere center
        p = ClosestPtPointTriangle(s, a, b, c);

        // Sphere and triangle intersect if the (squared) distance from sphere
        // center to point p is less than the (squared) sphere radius
        v = s - p;
        return Vector3.Dot(v, v);
        //return Vector3.Dot(v, v) <= radius * radius;
    }

    public static Vector3 ClosestPtPointTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        // Check if P in vertex region outside A
        Vector3 ab = b - a;
        Vector3 ac = c - a;
        Vector3 ap = p - a;
        float d1 = Vector3.Dot(ab, ap);
        float d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0.0f && d2 <= 0.0f) return a; // barycentric coordinates (1,0,0)

        // Check if P in vertex region outside B
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp);
        float d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0.0f && d4 <= d3) return b; // barycentric coordinates (0,1,0)

        // Check if P in edge region of AB, if so return projection of P onto AB
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0.0f && d1 >= 0.0f && d3 <= 0.0f)
        {
            float v = d1 / (d1 - d3);
            return a + v * ab; // barycentric coordinates (1-v,v,0)
        }

        // Check if P in vertex region outside C
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp);
        float d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0.0f && d5 <= d6) return c; // barycentric coordinates (0,0,1)

        // Check if P in edge region of AC, if so return projection of P onto AC
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0.0f && d2 >= 0.0f && d6 <= 0.0f)
        {
            float w = d2 / (d2 - d6);
            return a + w * ac; // barycentric coordinates (1-w,0,w)
        }

        // Check if P in edge region of BC, if so return projection of P onto BC
        float va = d3 * d6 - d5 * d4;
        if (va <= 0.0f && (d4 - d3) >= 0.0f && (d5 - d6) >= 0.0f)
        {
            float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
            return b + w * (c - b); // barycentric coordinates (0,1-w,w)
        }

        // P inside face region. Compute Q through its barycentric coordinates (u,v,w)
        float denom = 1.0f / (va + vb + vc);
        float v2 = vb * denom;
        float w2 = vc * denom;
        return a + ab * v2 + ac * w2; // = u*a + v*b + w*c, u = va * denom = 1.0f - v - w
    }

    public static SectorMeta PlayerStart(List<StartPosition> positions, List<SectorMeta> sectors, Random rng, ref Vector3 playerStartPosition)
    {
        int randomIndex = rng.Next(0, positions.Count);

        StartPosition selectedPosition = positions[randomIndex];

        playerStartPosition = new Vector3(selectedPosition.playerStart.Z, selectedPosition.playerStart.Y + 1.25f, -selectedPosition.playerStart.X);

        SectorMeta CurrentSector = sectors[selectedPosition.sectorId];

        Console.WriteLine("Player start position created!");

        return CurrentSector;
    }

    public static void BuildObjects(List<StartSector> starts, List<Sector> sectors, List<StartPosition> positions)
    {
        for (int i = 0; i < starts.Count; i++)
        {
            StartPosition start = new StartPosition
            {
                playerStart = new Vector3(starts[i].location.X / 2 * 2.5f, sectors[starts[i].sector].floorHeight / 8 * 2.5f, starts[i].location.Y / 2 * 2.5f),

                sectorId = starts[i].sector
            };

            positions.Add(start);
        }

        Console.WriteLine("Objects built successfully!");
    }

    public static void LoadFromFile(string read, List<Vector2> vertices, List<int> vertexIndices, List<int> wallTypes, List<Sector> sectors, List<StartSector> starts)
    {
        string text = File.ReadAllText(read);

        string[] lines = text.Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("vertex"))
            {
                string[] parts = lines[i].Split('\t');

                if (parts.Length == 3)
                {
                    float y = float.Parse(parts[1]);

                    string[] xValues = parts[2].Split(' ');

                    for (int e = 0; e < xValues.Length; e++)
                    {
                        if (float.TryParse(xValues[e], out float x))
                        {
                            vertices.Add(new Vector2(x, y));
                        }
                    }
                }
            }

            if (lines[i].StartsWith("sector"))
            {
                Sector sector = new Sector();

                string[] parts = lines[i].Split('\t');

                if (parts.Length == 3)
                {
                    string[] heightParts = parts[1].Split(' ');

                    if (heightParts.Length == 2)
                    {
                        sector.floorHeight = float.Parse(heightParts[0]);
                        sector.ceilingHeight = float.Parse(heightParts[1]);
                    }

                    string[] values = parts[2].Split(' ');

                    int half = values.Length / 2;

                    sector.vertexStartIndex = vertexIndices.Count;
                    sector.wallTypesIndexStart = wallTypes.Count;

                    for (int e = 0; e < values.Length; e++)
                    {
                        if (int.TryParse(values[e], out int val))
                        {
                            if (e < half)
                            {
                                vertexIndices.Add(val);
                                sector.vertexCount += 1;
                            }
                            else
                            {
                                wallTypes.Add(val);
                                sector.wallTypesCount += 1;
                            }
                        }
                    }
                }

                sectors.Add(sector);
            }

            if (lines[i].StartsWith("player"))
            {
                StartSector start = new StartSector();

                string[] parts = lines[i].Split('\t');

                if (parts.Length == 4)
                {
                    string[] locationParts = parts[1].Split(' ');

                    if (locationParts.Length == 2)
                    {
                        float x = float.Parse(locationParts[0]);

                        float y = float.Parse(locationParts[1]);

                        start.location = new Vector2(x, y);
                    }

                    start.angle = float.Parse(parts[2]);

                    start.sector = int.Parse(parts[3]);
                }

                starts.Add(start);
            }
        }

        Console.WriteLine($"Loaded {vertices.Count} vertices.");
        Console.WriteLine($"Loaded {sectors.Count} sectors.");
        Console.WriteLine($"Loaded {starts.Count} player starts.");
    }

    public static float GetPlaneSignedDistanceToPoint(MathematicalPlane plane, Vector3 point)
    {
        return Vector3.Dot(plane.normal, point) + plane.distance;
    }

    public static Vector4 ConvertWorldToClip(Matrix4x4 viewProj, Vector3 vertex)
    {
        Vector4 v = new Vector4(vertex.X, vertex.Y, vertex.Z, 1.0f);
        return Vector4.Transform(v, viewProj);
    }

    public static Vector3 ConvertClipToNDC(Vector4 vertex)
    {
        float invw = 1.0f / vertex.W;

        return new Vector3(vertex.X * invw, vertex.Y * invw, vertex.Z * invw);
    }

    public static void BuildGeometry(List<Sector> sectors, List<int> vertexIndices, List<int> wallTypes, List<Vector2> vertices, double Ceiling, double Floor, List<Vertex> temporaryVertices, List<int> temporaryTriangles, MathematicalPlane LeftPlane, MathematicalPlane TopPlane, List<MathematicalPlane> planes, List<Vector3> edges, List<int> lines, List<PortalMeta> portals, List<Vector3> ceilingVertices, List<Vector3> ceilingTextures, List<int> ceilingTriangles, List<Vector3> floorVertices, List<Vector3> floorTextures, List<int> floorTriangles, List<MeshMeta> meshes, List<Vertex> Vertices, List<int> Indices, List<SectorMeta> Sectors, List<PlaneMeta> Contains)
    {
        int portalStart = 0;

        int planeStart = 0;

        int verticesStart = 0;

        int indicesStart = 0;

        int portalNumber = 0;

        for (int i = 0; i < sectors.Count; i++)
        {
            temporaryVertices.Clear();

            temporaryTriangles.Clear();

            int portalCount = 0;

            int planeCount = 0;

            Sector sector = sectors[i];

            for (int e = sector.vertexStartIndex; e < sector.vertexStartIndex + sector.vertexCount; e++)
            {
                int localIndex = e - sector.vertexStartIndex;

                int current = vertexIndices[e];

                int next = vertexIndices[sector.vertexStartIndex + ((localIndex + 1) % sector.vertexCount)];

                int wall = wallTypes[sector.wallTypesIndexStart + ((localIndex + 1) % sector.wallTypesCount)];

                double X1 = -vertices[current].X / 2 * 2.5f;
                double Z1 = vertices[current].Y / 2 * 2.5f;

                double X0 = -vertices[next].X / 2 * 2.5f;
                double Z0 = vertices[next].Y / 2 * 2.5f;

                if (wall == -1)
                {
                    double V0 = sector.floorHeight / 8 * 2.5f;
                    double V1 = sector.ceilingHeight / 8 * 2.5f;

                    int baseVert = temporaryVertices.Count;

                    Vector3 pos0 = new Vector3((float)Z0, (float)V0, (float)X0);
                    Vector3 pos1 = new Vector3((float)Z0, (float)V1, (float)X0);
                    Vector3 pos2 = new Vector3((float)Z1, (float)V1, (float)X1);
                    Vector3 pos3 = new Vector3((float)Z1, (float)V0, (float)X1);

                    Vector3 n = Vector3.Normalize(Vector3.Cross(pos1 - pos0, pos2 - pos0));

                    Vector3 leftPlaneNormal = Vector3.Normalize(pos2 - pos1);
                    float leftPlaneDistance = -Vector3.Dot(leftPlaneNormal, pos1);

                    Vector3 topPlaneNormal = Vector3.Normalize(pos1 - pos0);
                    float topPlaneDistance = -Vector3.Dot(topPlaneNormal, pos1);

                    LeftPlane = new MathematicalPlane { normal = leftPlaneNormal, distance = leftPlaneDistance };
                    TopPlane = new MathematicalPlane { normal = topPlaneNormal, distance = topPlaneDistance };

                    temporaryVertices.Add(new Vertex { v = pos0, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos0) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos0) / 2.5f, 0) });
                    temporaryVertices.Add(new Vertex { v = pos1, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos1) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos1) / 2.5f, 0) });
                    temporaryVertices.Add(new Vertex { v = pos2, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos2) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos2) / 2.5f, 0) });
                    temporaryVertices.Add(new Vertex { v = pos3, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos3) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos3) / 2.5f, 0) });

                    temporaryTriangles.Add(baseVert);
                    temporaryTriangles.Add(baseVert + 1);
                    temporaryTriangles.Add(baseVert + 2);
                    temporaryTriangles.Add(baseVert);
                    temporaryTriangles.Add(baseVert + 2);
                    temporaryTriangles.Add(baseVert + 3);

                    MathematicalPlane plane = new MathematicalPlane { normal = n, distance = -Vector3.Dot(n, pos0) };
                    planes.Add(plane);
                    planeCount += 1;
                }
                else
                {
                    if (sector.ceilingHeight > sectors[wall].ceilingHeight)
                    {
                        if (sector.floorHeight < sectors[wall].ceilingHeight)
                        {
                            double C0 = sector.ceilingHeight / 8 * 2.5f;
                            Ceiling = sector.ceilingHeight > sectors[wall].ceilingHeight ? sectors[wall].ceilingHeight / 8 * 2.5f : sector.ceilingHeight / 8 * 2.5f;

                            int baseVert = temporaryVertices.Count;

                            Vector3 pos0 = new Vector3((float)Z0, (float)Ceiling, (float)X0);
                            Vector3 pos1 = new Vector3((float)Z0, (float)C0, (float)X0);
                            Vector3 pos2 = new Vector3((float)Z1, (float)C0, (float)X1);
                            Vector3 pos3 = new Vector3((float)Z1, (float)Ceiling, (float)X1);

                            Vector3 n = Vector3.Normalize(Vector3.Cross(pos1 - pos0, pos2 - pos0));

                            Vector3 leftPlaneNormal = Vector3.Normalize(pos2 - pos1);
                            float leftPlaneDistance = -Vector3.Dot(leftPlaneNormal, pos1);

                            Vector3 topPlaneNormal = Vector3.Normalize(pos1 - pos0);
                            float topPlaneDistance = -Vector3.Dot(topPlaneNormal, pos1);

                            LeftPlane = new MathematicalPlane { normal = leftPlaneNormal, distance = leftPlaneDistance };
                            TopPlane = new MathematicalPlane { normal = topPlaneNormal, distance = topPlaneDistance };

                            temporaryVertices.Add(new Vertex { v = pos0, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos0) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos0) / 2.5f, 0) });
                            temporaryVertices.Add(new Vertex { v = pos1, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos1) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos1) / 2.5f, 0) });
                            temporaryVertices.Add(new Vertex { v = pos2, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos2) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos2) / 2.5f, 0) });
                            temporaryVertices.Add(new Vertex { v = pos3, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos3) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos3) / 2.5f, 0) });

                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 1);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert + 3);

                            MathematicalPlane plane = new MathematicalPlane { normal = n, distance = -Vector3.Dot(n, pos0) };
                            planes.Add(plane);
                            planeCount += 1;
                        }
                        else
                        {
                            double C0 = sector.ceilingHeight / 8 * 2.5f;
                            double C1 = sector.floorHeight / 8 * 2.5f;

                            int baseVert = temporaryVertices.Count;

                            Vector3 pos0 = new Vector3((float)Z0, (float)C1, (float)X0);
                            Vector3 pos1 = new Vector3((float)Z0, (float)C0, (float)X0);
                            Vector3 pos2 = new Vector3((float)Z1, (float)C0, (float)X1);
                            Vector3 pos3 = new Vector3((float)Z1, (float)C1, (float)X1);

                            Vector3 n = Vector3.Normalize(Vector3.Cross(pos1 - pos0, pos2 - pos0));

                            Vector3 leftPlaneNormal = Vector3.Normalize(pos2 - pos1);
                            float leftPlaneDistance = -Vector3.Dot(leftPlaneNormal, pos1);

                            Vector3 topPlaneNormal = Vector3.Normalize(pos1 - pos0);
                            float topPlaneDistance = -Vector3.Dot(topPlaneNormal, pos1);

                            LeftPlane = new MathematicalPlane { normal = leftPlaneNormal, distance = leftPlaneDistance };
                            TopPlane = new MathematicalPlane { normal = topPlaneNormal, distance = topPlaneDistance };

                            temporaryVertices.Add(new Vertex { v = pos0, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos0) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos0) / 2.5f, 0) });
                            temporaryVertices.Add(new Vertex { v = pos1, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos1) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos1) / 2.5f, 0) });
                            temporaryVertices.Add(new Vertex { v = pos2, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos2) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos2) / 2.5f, 0) });
                            temporaryVertices.Add(new Vertex { v = pos3, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos3) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos3) / 2.5f, 0) });

                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 1);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert + 3);

                            MathematicalPlane plane = new MathematicalPlane { normal = n, distance = -Vector3.Dot(n, pos0) };

                            planes.Add(plane);

                            planeCount += 1;
                        }
                    }
                    if (sectors[wall].ceilingHeight != sectors[wall].floorHeight)
                    {
                        if (sector.ceilingHeight > sectors[wall].ceilingHeight)
                        {
                            Ceiling = sectors[wall].ceilingHeight / 8 * 2.5f;
                        }
                        else
                        {
                            Ceiling = sector.ceilingHeight / 8 * 2.5f;
                        }
                        if (sector.floorHeight > sectors[wall].floorHeight)
                        {
                            Floor = sector.floorHeight / 8 * 2.5f;
                        }
                        else
                        {
                            Floor = sectors[wall].floorHeight / 8 * 2.5f;
                        }

                        int baseVert = edges.Count;

                        int baseStartIndex = lines.Count;

                        edges.Add(new Vector3((float)Z0, (float)Floor, (float)X0));
                        edges.Add(new Vector3((float)Z0, (float)Ceiling, (float)X0));
                        edges.Add(new Vector3((float)Z1, (float)Ceiling, (float)X1));
                        edges.Add(new Vector3((float)Z1, (float)Floor, (float)X1));

                        lines.Add(baseVert);
                        lines.Add(baseVert + 1);
                        lines.Add(baseVert + 1);
                        lines.Add(baseVert + 2);
                        lines.Add(baseVert + 2);
                        lines.Add(baseVert + 3);
                        lines.Add(baseVert + 3);
                        lines.Add(baseVert);

                        Vector3 v0 = edges[baseVert];
                        Vector3 v1 = edges[baseVert + 1];
                        Vector3 v2 = edges[baseVert + 2];

                        Vector3 n = Vector3.Normalize(Vector3.Cross(v1 - v0, v2 - v0));

                        PortalMeta transformedportal = new PortalMeta
                        {
                            plane = planes.Count,

                            sectorId = i,

                            connectedSectorId = wall,

                            edgeStartIndex = baseStartIndex,

                            edgeCount = 8,

                            portalId = portalNumber
                        };

                        portals.Add(transformedportal);

                        MathematicalPlane plane = new MathematicalPlane
                        {
                            normal = n,
                            distance = -Vector3.Dot(n, v0)
                        };

                        planes.Add(plane);

                        portalCount += 1;

                        planeCount += 1;

                        portalNumber += 1;
                    }

                    if (sector.floorHeight < sectors[wall].floorHeight)
                    {
                        if (sector.ceilingHeight > sectors[wall].floorHeight)
                        {
                            double F0 = sector.floorHeight / 8 * 2.5f;
                            Floor = sector.floorHeight > sectors[wall].floorHeight ? sector.floorHeight / 8 * 2.5f : sectors[wall].floorHeight / 8 * 2.5f;
                            int baseVert = temporaryVertices.Count;
                            Vector3 pos0 = new Vector3((float)Z0, (float)F0, (float)X0);
                            Vector3 pos1 = new Vector3((float)Z0, (float)Floor, (float)X0);
                            Vector3 pos2 = new Vector3((float)Z1, (float)Floor, (float)X1);
                            Vector3 pos3 = new Vector3((float)Z1, (float)F0, (float)X1);
                            Vector3 n = Vector3.Normalize(Vector3.Cross(pos1 - pos0, pos2 - pos0));
                            Vector3 leftPlaneNormal = Vector3.Normalize(pos2 - pos1);
                            float leftPlaneDistance = -Vector3.Dot(leftPlaneNormal, pos1);
                            Vector3 topPlaneNormal = Vector3.Normalize(pos1 - pos0);
                            float topPlaneDistance = -Vector3.Dot(topPlaneNormal, pos1);
                            LeftPlane = new MathematicalPlane { normal = leftPlaneNormal, distance = leftPlaneDistance };
                            TopPlane = new MathematicalPlane { normal = topPlaneNormal, distance = topPlaneDistance };
                            temporaryVertices.Add(new Vertex { v = pos0, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos0) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos0) / 2.5f, 3) });
                            temporaryVertices.Add(new Vertex { v = pos1, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos1) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos1) / 2.5f, 3) });
                            temporaryVertices.Add(new Vertex { v = pos2, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos2) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos2) / 2.5f, 3) });
                            temporaryVertices.Add(new Vertex { v = pos3, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos3) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos3) / 2.5f, 3) });
                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 1);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert + 3);
                            MathematicalPlane plane = new MathematicalPlane { normal = n, distance = -Vector3.Dot(n, pos0) };
                            planes.Add(plane);
                            planeCount += 1;
                        }
                        else
                        {
                            double F0 = sector.floorHeight / 8 * 2.5f;
                            double F1 = sector.ceilingHeight / 8 * 2.5f;
                            int baseVert = temporaryVertices.Count;
                            Vector3 pos0 = new Vector3((float)Z0, (float)F0, (float)X0);
                            Vector3 pos1 = new Vector3((float)Z0, (float)F1, (float)X0);
                            Vector3 pos2 = new Vector3((float)Z1, (float)F1, (float)X1);
                            Vector3 pos3 = new Vector3((float)Z1, (float)F0, (float)X1);
                            Vector3 n = Vector3.Normalize(Vector3.Cross(pos1 - pos0, pos2 - pos0));
                            Vector3 leftPlaneNormal = Vector3.Normalize(pos2 - pos1);
                            float leftPlaneDistance = -Vector3.Dot(leftPlaneNormal, pos1);
                            Vector3 topPlaneNormal = Vector3.Normalize(pos1 - pos0);
                            float topPlaneDistance = -Vector3.Dot(topPlaneNormal, pos1);
                            LeftPlane = new MathematicalPlane { normal = leftPlaneNormal, distance = leftPlaneDistance };
                            TopPlane = new MathematicalPlane { normal = topPlaneNormal, distance = topPlaneDistance };
                            temporaryVertices.Add(new Vertex { v = pos0, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos0) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos0) / 2.5f, 3) });
                            temporaryVertices.Add(new Vertex { v = pos1, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos1) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos1) / 2.5f, 3) });
                            temporaryVertices.Add(new Vertex { v = pos2, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos2) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos2) / 2.5f, 3) });
                            temporaryVertices.Add(new Vertex { v = pos3, n = n, t = new Vector3(GetPlaneSignedDistanceToPoint(LeftPlane, pos3) / 2.5f, GetPlaneSignedDistanceToPoint(TopPlane, pos3) / 2.5f, 3) });
                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 1);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert);
                            temporaryTriangles.Add(baseVert + 2);
                            temporaryTriangles.Add(baseVert + 3);
                            MathematicalPlane plane = new MathematicalPlane { normal = n, distance = -Vector3.Dot(n, pos0) };
                            planes.Add(plane);
                            planeCount += 1;
                        }
                    }
                }
            }

            if (sector.floorHeight != sector.ceilingHeight)
            {
                floorVertices.Clear();
                ceilingVertices.Clear();
                floorTextures.Clear();
                ceilingTextures.Clear();

                float tinyNumber = 1e-6f;

                for (int e = sector.vertexStartIndex; e < sector.vertexStartIndex + sector.vertexCount; ++e)
                {
                    double YF = sector.floorHeight / 8 * 2.5f;
                    double YC = sector.ceilingHeight / 8 * 2.5f;
                    double X = -vertices[vertexIndices[e]].X / 2 * 2.5f;
                    double Z = vertices[vertexIndices[e]].Y / 2 * 2.5f;

                    float OX = -(float)X / 2.5f;
                    float OY = (float)Z / 2.5f;

                    floorVertices.Add(new Vector3((float)Z, (float)YF, (float)X));
                    ceilingVertices.Add(new Vector3((float)Z, (float)YC, (float)X));
                    floorTextures.Add(new Vector3(OY, OX, 1));
                    ceilingTextures.Add(new Vector3(OY, OX, 2));
                }

                floorVertices.Reverse();
                floorTextures.Reverse();

                floorTriangles.Clear();

                for (int e = 0; e < floorVertices.Count - 2; e++)
                {
                    Vector3 v0 = floorVertices[0];
                    Vector3 v1 = floorVertices[e + 1];
                    Vector3 v2 = floorVertices[e + 2];

                    Vector3 e0 = v1 - v0;
                    Vector3 e1 = v2 - v1;
                    Vector3 e2 = v2 - v0;

                    if (e0.LengthSquared() < tinyNumber || e1.LengthSquared() < tinyNumber || e2.LengthSquared() < tinyNumber)
                    {
                        continue;
                    }

                    Vector3 ef = Vector3.Cross(e0, e2);

                    if (ef.LengthSquared() < tinyNumber)
                    {
                        continue;
                    }

                    floorTriangles.Add(0);
                    floorTriangles.Add(e + 1);
                    floorTriangles.Add(e + 2);
                }

                ceilingTriangles.Clear();

                for (int e = 0; e < ceilingVertices.Count - 2; e++)
                {
                    Vector3 v0 = ceilingVertices[0];
                    Vector3 v1 = ceilingVertices[e + 1];
                    Vector3 v2 = ceilingVertices[e + 2];

                    Vector3 e0 = v1 - v0;
                    Vector3 e1 = v2 - v1;
                    Vector3 e2 = v2 - v0;

                    if (e0.LengthSquared() < tinyNumber || e1.LengthSquared() < tinyNumber || e2.LengthSquared() < tinyNumber)
                    {
                        continue;
                    }

                    Vector3 ec = Vector3.Cross(e0, e2);

                    if (ec.LengthSquared() < tinyNumber)
                    {
                        continue;
                    }

                    ceilingTriangles.Add(0);
                    ceilingTriangles.Add(e + 1);
                    ceilingTriangles.Add(e + 2);
                }
                int baseFloor = temporaryVertices.Count;
                Vector3 f0 = floorVertices[floorTriangles[0]];
                Vector3 f1 = floorVertices[floorTriangles[1]];
                Vector3 f2 = floorVertices[floorTriangles[2]];
                Vector3 f = Vector3.Normalize(Vector3.Cross(f1 - f0, f2 - f0));
                for (int e = 0; e < floorVertices.Count; e++)
                {
                    temporaryVertices.Add(new Vertex { v = floorVertices[e], t = floorTextures[e], n = f });
                }
                for (int e = 0; e < floorTriangles.Count; e++)
                {
                    temporaryTriangles.Add(baseFloor + floorTriangles[e]);
                }
                MathematicalPlane floorPlane = new MathematicalPlane { normal = f, distance = -Vector3.Dot(f, f0) };
                planes.Add(floorPlane);
                planeCount += 1;
                int baseCeiling = temporaryVertices.Count;
                Vector3 ceil0 = ceilingVertices[ceilingTriangles[0]];
                Vector3 ceil1 = ceilingVertices[ceilingTriangles[1]];
                Vector3 ceil2 = ceilingVertices[ceilingTriangles[2]];
                Vector3 c = Vector3.Normalize(Vector3.Cross(ceil1 - ceil0, ceil2 - ceil0));
                for (int e = 0; e < ceilingVertices.Count; e++)
                {
                    temporaryVertices.Add(new Vertex { v = ceilingVertices[e], t = ceilingTextures[e], n = c });
                }
                for (int e = 0; e < ceilingTriangles.Count; e++)
                {
                    temporaryTriangles.Add(baseCeiling + ceilingTriangles[e]);
                }
                MathematicalPlane ceilingPlane = new MathematicalPlane { normal = c, distance = -Vector3.Dot(c, ceil0) };
                planes.Add(ceilingPlane);
                planeCount += 1;
            }

            SectorMeta sectorMeta = new SectorMeta
            {
                sectorId = i,
                rectangle = 0,
                portalStartIndex = portalStart,
                portalCount = portalCount
            };

            PlaneMeta planeMeta = new PlaneMeta
            {
                planeStartIndex = planeStart,
                planeCount = planeCount
            };

            Sectors.Add(sectorMeta);

            Contains.Add(planeMeta);

            Vertices.AddRange(temporaryVertices);

            for (int j = 0; j < temporaryTriangles.Count; j++)
            {
                int globalIndex = temporaryTriangles[j] + verticesStart;
                Indices.Add(globalIndex);
            }

            MeshMeta mesh = new MeshMeta
            {
                verticesStartIndex = verticesStart,
                verticesCount = temporaryVertices.Count,
                indicesStartIndex = indicesStart,
                indicesCount = temporaryTriangles.Count,
                triangles = temporaryTriangles.Count / 3,
                sectorId = i
            };

            meshes.Add(mesh);

            verticesStart += temporaryVertices.Count;

            indicesStart += temporaryTriangles.Count;

            portalStart += portalCount;

            planeStart += planeCount;
        }

        Console.WriteLine("Level built successfully!");
    }

    public static Vector4 MakeRectangleWithEdges(
     Vector4 rectangle,
     PortalMeta portal,
     List<Vector3> OutEdgeVertices,
     Matrix4x4 CamViewProj,
     List<Vector3> edges,
     List<int> lines,
     EdgeVertex[] processBuffer,
     EdgeVertex[] temporaryBuffer)
    {
        OutEdgeVertices.Clear();

        int processCount = 0;

        for (int a = portal.edgeStartIndex; a < portal.edgeStartIndex + portal.edgeCount; a += 2)
        {
            Vector4 v0clip = ConvertWorldToClip(CamViewProj, edges[lines[a]]);
            Vector4 v1clip = ConvertWorldToClip(CamViewProj, edges[lines[a + 1]]);

            processBuffer[processCount] = new EdgeVertex { c = v0clip, b = true };
            processBuffer[processCount + 1] = new EdgeVertex { c = v1clip, b = true };
            processCount += 2;
        }

        for (int b = 0; b < 6; b++)
        {
            int intersection = 0;
            int temporaryCount = 0;

            Vector4 intersectionPoint0 = Vector4.Zero;
            Vector4 intersectionPoint1 = Vector4.Zero;

            for (int c = 0; c < processCount; c += 2)
            {
                if (!processBuffer[c].b && !processBuffer[c + 1].b)
                {
                    continue;
                }

                Vector4 v0 = processBuffer[c].c;
                Vector4 v1 = processBuffer[c + 1].c;

                float minX = rectangle.X;
                float minY = rectangle.Y;
                float maxX = rectangle.Z;
                float maxY = rectangle.W;

                float d0, d1;
                switch (b)
                {
                    case 0: d0 = v0.X - minX * v0.W; d1 = v1.X - minX * v1.W; break; // Left
                    case 1: d0 = maxX * v0.W - v0.X; d1 = maxX * v1.W - v1.X; break; // Right
                    case 2: d0 = v0.Y - minY * v0.W; d1 = v1.Y - minY * v1.W; break; // Bottom
                    case 3: d0 = maxY * v0.W - v0.Y; d1 = maxY * v1.W - v1.Y; break; // Top
                    case 4: d0 = v0.Z; d1 = v1.Z; break; // Near
                    case 5: d0 = v0.W - v0.Z; d1 = v1.W - v1.Z; break; // Far
                    default: d0 = 0; d1 = 0; break;
                }

                bool b0 = d0 >= 0;
                bool b1 = d1 >= 0;

                if (b0 && b1)
                {
                    continue;
                }
                else if (b0 != b1)
                {
                    Vector4 point0, point1;
                    float t = d0 / (d0 - d1);
                    Vector4 intersectionPoint = Vector4.Lerp(v0, v1, t);

                    if (b0)
                    {
                        point0 = v0;
                        point1 = intersectionPoint;
                        intersectionPoint0 = intersectionPoint;
                    }
                    else
                    {
                        point0 = intersectionPoint;
                        point1 = v1;
                        intersectionPoint1 = intersectionPoint;
                    }

                    temporaryBuffer[temporaryCount] = new EdgeVertex { c = point0, b = true };
                    temporaryBuffer[temporaryCount + 1] = new EdgeVertex { c = point1, b = true };
                    temporaryCount += 2;

                    processBuffer[c].b = false;
                    processBuffer[c + 1].b = false;

                    intersection += 1;
                }
                else
                {
                    processBuffer[c].b = false;
                    processBuffer[c + 1].b = false;
                }
            }

            if (intersection == 2)
            {
                for (int d = 0; d < temporaryCount; d += 2)
                {
                    processBuffer[processCount] = temporaryBuffer[d];
                    processBuffer[processCount + 1] = temporaryBuffer[d + 1];
                    processCount += 2;
                }

                processBuffer[processCount] = new EdgeVertex { c = intersectionPoint0, b = true };
                processBuffer[processCount + 1] = new EdgeVertex { c = intersectionPoint1, b = true };
                processCount += 2;
            }
        }

        for (int e = 0; e < processCount; e += 2)
        {
            if (processBuffer[e].b && processBuffer[e + 1].b)
            {
                OutEdgeVertices.Add(ConvertClipToNDC(processBuffer[e].c));
                OutEdgeVertices.Add(ConvertClipToNDC(processBuffer[e + 1].c));
            }
        }

        if (OutEdgeVertices.Count < 6 || OutEdgeVertices.Count % 2 == 1)
        {
            return Vector4.Zero;
        }

        float xmin = float.PositiveInfinity, ymin = float.PositiveInfinity;
        float xmax = float.NegativeInfinity, ymax = float.NegativeInfinity;

        for (int i = 0; i < OutEdgeVertices.Count; i++)
        {
            Vector3 ndc = OutEdgeVertices[i];
            xmin = MathF.Min(xmin, ndc.X);
            xmax = MathF.Max(xmax, ndc.X);
            ymin = MathF.Min(ymin, ndc.Y);
            ymax = MathF.Max(ymax, ndc.Y);
        }

        return new Vector4(xmin, ymin, xmax, ymax);
    }
}
