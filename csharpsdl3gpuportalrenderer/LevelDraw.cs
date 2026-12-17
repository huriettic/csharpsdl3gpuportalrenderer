using SDL3;
using System.Numerics;
using System.Runtime.InteropServices;
using static LevelFunctions;

public static class LevelDraw
{
    private const int Width = 1920;
    private const int Height = 1080;

    static ulong lastCounter = SDL.GetPerformanceCounter();
    static ulong frequency = SDL.GetPerformanceFrequency();

    static List<Vector2> vertices = new();
    static List<Sector> sectors = new();
    static List<StartSector> starts = new();

    static double Ceiling;
    static double Floor;
    static bool radius;
    static bool check;
    static float planeDistance;

    static List<Vertex> temporaryVertices = new();
    static List<int> temporaryTriangles = new();

    static List<Vector3> ceilingVertices = new();
    static List<int> ceilingTriangles = new();
    static List<Vector3> floorVertices = new();
    static List<int> floorTriangles = new();
    static List<Vector3> floorTextures = new();
    static List<Vector3> ceilingTextures = new();

    static List<Vector3> OutEdgeVertices = new();
    static EdgeVertex[] processEdges = new EdgeVertex[128];
    static EdgeVertex[] temporaryEdges = new EdgeVertex[128];

    static List<int> vertexIndices = new List<int>();
    static List<int> wallTypes = new List<int>();
    static List<SectorMeta> Sectors = new();
    static List<List<SectorMeta>> ListOfSectorLists = new();
    static Vector4[] ArrayOfRectangles = Array.Empty<Vector4>();
    static int[] visibleSectors = Array.Empty<int>();
    static int[] contactingSectors = Array.Empty<int>();
    static Random rng = new();

    static MathematicalPlane LeftPlane;
    static MathematicalPlane TopPlane;

    static SectorMeta CurrentSector;
    static Vector3 playerStartPosition;

    [StructLayout(LayoutKind.Sequential)]
    struct CameraData
    {
        public Matrix4x4 ViewProjection;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PortalData
    {
        public Vector4 PortalRect;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SunLightBuffer
    {
        public Vector3 Direction;
        public float Ambient;
        public Vector3 Color;
        public float Intensity;
    }

    const string VertexShaderHlsl = """
    cbuffer CameraData : register(b0, space1)
    {
        row_major float4x4 ViewProjection;
    };

    cbuffer PortalData : register(b1, space1)
    {
        float4 PortalRect;
    };

    struct VertexInput
    {
        float3 Position : TEXCOORD0;
        float3 UV       : TEXCOORD1;
        float3 Normal   : TEXCOORD2;
    };

    struct VertexOutput
    {
        float4 Position            : SV_Position;
        float2 UV                  : TEXCOORD0;
        nointerpolation uint Slice : TEXCOORD1;
        float3 Normal              : TEXCOORD2;
        float4 ClipDistance        : SV_ClipDistance0;
    };

    VertexOutput VSMain(VertexInput input)
    {
        VertexOutput output;
        float4 clipPos = mul(float4(input.Position, 1.0f), ViewProjection);

        output.Position = clipPos;
        output.UV = input.UV.xy;
        output.Slice = (uint)round(input.UV.z);
        output.Normal = input.Normal;

        float xmin = PortalRect.x;
        float ymin = PortalRect.y;
        float xmax = PortalRect.z;
        float ymax = PortalRect.w;

        output.ClipDistance.x = clipPos.x - (xmin * clipPos.w); // Left
        output.ClipDistance.y = (xmax * clipPos.w) - clipPos.x; // Right
        output.ClipDistance.z = clipPos.y - (ymin * clipPos.w); // Bottom
        output.ClipDistance.w = (ymax * clipPos.w) - clipPos.y; // Top

        return output;
    }
    """;

    const string FragmentShaderHlsl = """
    cbuffer SunLightBuffer : register(b0, space3)
    {
        float3 SunDirection;
        float  Ambient;
        float3 SunColor;
        float  Intensity;
    };

    Texture2DArray<float4> DiffuseTex : register(t0, space2);
    SamplerState           LinearSamp : register(s0, space2);

    struct FragmentInput
    {
        float4 Position            : SV_Position;
        float2 UV                  : TEXCOORD0;
        nointerpolation uint Slice : TEXCOORD1;
        float3 Normal              : TEXCOORD2;
    };

    float4 FSMain(FragmentInput input) : SV_Target0
    {
        float4 texColor = DiffuseTex.Sample(LinearSamp, float3(input.UV, input.Slice));

        float3 normal = normalize(input.Normal);
        float3 lightDir = normalize(SunDirection);

        float diff = max(dot(normal, lightDir), 0.0f) * Intensity;
        float3 finalLight = SunColor * (Ambient + diff);

        return float4(texColor.rgb * finalLight, texColor.a);
    }
    """;

    [Serializable]
    public static class TopLevelLists
    {
        public static List<Vector3> edges = new();
        public static List<int> lines = new();
        public static List<Vertex> vertices = new();
        public static List<int> indices = new();
        public static List<MeshMeta> meshes = new();
        public static List<MathematicalPlane> planes = new();
        public static List<PortalMeta> portals = new();
        public static List<SectorMeta> sectors = new();
        public static List<PlaneMeta> contains = new();
        public static List<StartPosition> positions = new();
    }

    static void CopyPngToTransferBuffer(string filePath, IntPtr destPtr, int expectedWidth, int expectedHeight)
    {
        IntPtr rawSurface = SDL.LoadPNG(filePath);
        if (rawSurface == IntPtr.Zero)
            throw new Exception($"Failed to load PNG '{filePath}': {SDL.GetError()}");

        IntPtr surfacePtr = SDL.ConvertSurface(rawSurface, SDL.PixelFormat.ABGR8888);
        SDL.DestroySurface(rawSurface);

        if (surfacePtr == IntPtr.Zero)
            throw new Exception($"Failed to convert PNG '{filePath}': {SDL.GetError()}");

        try
        {
            var surface = Marshal.PtrToStructure<SDL.Surface>(surfacePtr);

            if (surface.Width != expectedWidth || surface.Height != expectedHeight)
            {
                IntPtr scaledPtr = SDL.ScaleSurface(surfacePtr, expectedWidth, expectedHeight, SDL.ScaleMode.Nearest);
                if (scaledPtr == IntPtr.Zero)
                    throw new Exception($"Failed to scale PNG '{filePath}': {SDL.GetError()}");

                SDL.DestroySurface(surfacePtr);
                surfacePtr = scaledPtr;
                surface = Marshal.PtrToStructure<SDL.Surface>(surfacePtr);
            }

            int rowBytes = expectedWidth * 4;
            byte[] rowBuffer = new byte[rowBytes];

            for (int y = 0; y < expectedHeight; y++)
            {
                IntPtr srcRow = surface.Pixels + (y * surface.Pitch);
                IntPtr dstRow = destPtr + (y * rowBytes);

                Marshal.Copy(srcRow, rowBuffer, 0, rowBytes);
                Marshal.Copy(rowBuffer, 0, dstRow, rowBytes);
            }
        }
        finally
        {
            SDL.DestroySurface(surfacePtr);
        }
    }

    static IntPtr CompileHlslShader(IntPtr device, string hlslSource, string entryPoint, ShaderCross.ShaderStage stage)
    {
        IntPtr sourcePtr = Marshal.StringToCoTaskMemUTF8(hlslSource);
        IntPtr entryPtr = Marshal.StringToCoTaskMemUTF8(entryPoint);

        try
        {
            var hlslInfo = new ShaderCross.HLSLInfo
            {
                Source = sourcePtr,
                Entrypoint = entryPtr,
                ShaderStage = stage
            };

            IntPtr spirvPtr = ShaderCross.CompileSPIRVFromHLSL(ref hlslInfo, out nuint spirvSize);
            if (spirvPtr == IntPtr.Zero)
                throw new Exception($"HLSL to SPIR-V failed for {entryPoint}: {SDL.GetError()}");

            try
            {
                var spirvInfo = new ShaderCross.SPIRVInfo
                {
                    ByteCode = spirvPtr,
                    ByteCodeSize = spirvSize,
                    Entrypoint = entryPtr,
                    ShaderStage = stage
                };

                IntPtr metadataPtr = ShaderCross.ReflectGraphicsSPIRV(spirvPtr, spirvSize, 0);
                if (metadataPtr == IntPtr.Zero)
                    throw new Exception($"SPIR-V reflection failed for {entryPoint}: {SDL.GetError()}");

                var resourceInfo = Marshal.PtrToStructure<ShaderCross.GraphicsShaderResourceInfo>(metadataPtr);
                SDL.Free(metadataPtr);

                IntPtr shader = ShaderCross.CompileGraphicsShaderFromSPIRV(device, ref spirvInfo, ref resourceInfo, 0);
                if (shader == IntPtr.Zero)
                    throw new Exception($"SPIR-V to GPU Shader failed for {entryPoint}: {SDL.GetError()}");

                return shader;
            }
            finally
            {
                SDL.Free(spirvPtr);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(sourcePtr);
            Marshal.FreeCoTaskMem(entryPtr);
        }
    }

    public static class Camera3D
    {
        public static Vector3 Position = Vector3.Zero;
        public static Vector3 Rotation = Vector3.Zero;

        public static float FovRadians = MathF.PI / 3f;
        public static float AspectRatio = 16f / 9f;
        public static float NearClip = 0.3f;
        public static float FarClip = 1000f;

        public static Matrix4x4 ViewMatrix;
        public static Matrix4x4 ProjectionMatrix;
        public static Matrix4x4 ViewProjectionMatrix;

        public static void UpdateMatrices()
        {
            Quaternion camRot = Quaternion.CreateFromYawPitchRoll(Rotation.Y, Rotation.X, Rotation.Z);
            Matrix4x4 cameraWorld = Matrix4x4.CreateFromQuaternion(camRot) * Matrix4x4.CreateTranslation(Position);
            Matrix4x4.Invert(cameraWorld, out ViewMatrix);
            ProjectionMatrix = Matrix4x4.CreatePerspectiveFieldOfView(FovRadians, AspectRatio, NearClip, FarClip);
            ViewProjectionMatrix = ViewMatrix * ProjectionMatrix;
        }
    }
    public static class SDLPlayerController
    {
        public static Vector3 Position = playerStartPosition;
        public static float Speed = 6f;
        public static float Yaw = 0f;
        public static float Pitch = 0f;
        public static float MouseSensitivity = 0.1f;
        public static bool QuitRequested = false;
        public static void HandleMovement(float dt)
        {
            ReadOnlySpan<bool> keys = SDL.GetKeyboardState(out int numKeys);
            if (keys[(int)SDL.Scancode.Escape])
            {
                QuitRequested = true;
            }
            SDL.GetRelativeMouseState(out float mx, out float my);
            Yaw -= mx * MouseSensitivity;
            Pitch -= my * MouseSensitivity;
            Pitch = Math.Clamp(Pitch, -89f, 89f);
            float yawRad = Yaw * (MathF.PI / 180f);
            float pitchRad = Pitch * (MathF.PI / 180f);
            Vector3 forward = new Vector3(-MathF.Sin(yawRad) * MathF.Cos(pitchRad), MathF.Sin(pitchRad), -MathF.Cos(yawRad) * MathF.Cos(pitchRad));
            forward = Vector3.Normalize(forward);
            if (keys[(int)SDL.Scancode.W]) Position += forward * Speed * dt;
            if (keys[(int)SDL.Scancode.S]) Position -= forward * Speed * dt;
            Vector3 right = new Vector3(MathF.Sin(yawRad + MathF.PI / 2f), 0f, MathF.Cos(yawRad + MathF.PI / 2f));
            if (keys[(int)SDL.Scancode.A]) Position -= right * Speed * dt;
            if (keys[(int)SDL.Scancode.D]) Position += right * Speed * dt;
        }
        public static void SetCollision(int[] contactingSectors, List<MeshMeta> collision, List<Vertex> vertices, List<int> triangles)
        {
            float Radius = 1.25f;
            Vector3 pos = Position;
            for (int a = 0; a < contactingSectors.Length; a++)
            {
                if (contactingSectors[a] == 0) continue;
                MeshMeta collide = collision[a];
                for (int t = collide.indicesStartIndex; t < collide.indicesStartIndex + collide.indicesCount; t += 3)
                {
                    Vector3 A = vertices[triangles[t]].v;
                    Vector3 B = vertices[triangles[t + 1]].v;
                    Vector3 C = vertices[triangles[t + 2]].v;
                    Vector3 closest = Vector3.Zero;
                    Vector3 diff = Vector3.Zero;
                    float distSq = TestSphereTriangle(pos, A, B, C, Radius, ref closest, ref diff);
                    if (distSq > Radius * Radius) continue;
                    float dist = MathF.Sqrt(distSq);
                    Vector3 normal;
                    float penetration;
                    if (dist > 1e-6f)
                    {
                        normal = diff / dist;
                        penetration = Radius - dist;
                    }
                    else
                    {
                        normal = Vector3.Normalize(Vector3.Cross(B - A, C - A));
                        penetration = Radius;
                    }
                    pos += normal * penetration;
                }
            }
            Position = pos;
        }
        public static void UpdateCamera()
        {
            Camera3D.Rotation = new Vector3(Pitch * (MathF.PI / 180f), Yaw * (MathF.PI / 180f), 0f);
            Camera3D.Position = new Vector3(Position.X + 0.01f, Position.Y, Position.Z);
            Camera3D.UpdateMatrices();
        }
    }
    public static float GetDeltaTime()
    {
        ulong currentCounter = SDL.GetPerformanceCounter();
        float dt = (float)(currentCounter - lastCounter) / frequency;
        lastCounter = currentCounter;
        return dt;
    }
    static IntPtr CreateDepthTexture(IntPtr device, uint width, uint height)
    {
        return SDL.CreateGPUTexture(device, new SDL.GPUTextureCreateInfo
        {
            Type = SDL.GPUTextureType.TextureType2D,
            Format = SDL.GPUTextureFormat.D32Float,
            Usage = SDL.GPUTextureUsageFlags.DepthStencilTarget,
            Width = width,
            Height = height,
            LayerCountOrDepth = 1,
            NumLevels = 1
        });
    }
    static void Main(string[] args)
    {
        string levelPortals = Path.GetFullPath("assets/map-clear.txt");
        if (!File.Exists(levelPortals))
        {
            string levelTH = Path.GetFullPath("assets/twohallways-clear.txt");
            if (!File.Exists(levelTH))
            {
                Console.WriteLine("Level file not found!");
                return;
            }
            LoadFromFile(levelTH, vertices, vertexIndices, wallTypes, sectors, starts);
        }
        else
        {
            LoadFromFile(levelPortals, vertices, vertexIndices, wallTypes, sectors, starts);
        }
        BuildObjects(starts, sectors, TopLevelLists.positions);
        BuildGeometry(
        sectors, vertexIndices, wallTypes, vertices, Ceiling, Floor,
        temporaryVertices, temporaryTriangles,
        LeftPlane, TopPlane,
        TopLevelLists.planes, TopLevelLists.edges, TopLevelLists.lines, TopLevelLists.portals,
        ceilingVertices, ceilingTextures, ceilingTriangles,
        floorVertices, floorTextures, floorTriangles,
        TopLevelLists.meshes,
        TopLevelLists.vertices,
        TopLevelLists.indices,
        TopLevelLists.sectors, TopLevelLists.contains
        );
        CurrentSector = PlayerStart(TopLevelLists.positions, TopLevelLists.sectors, rng, ref playerStartPosition);
        SDLPlayerController.Position = playerStartPosition;
        ListOfSectorLists = new List<List<SectorMeta>> { new(), new() };
        ArrayOfRectangles = new Vector4[TopLevelLists.sectors.Count * 32];
        visibleSectors = new int[TopLevelLists.sectors.Count];
        contactingSectors = new int[TopLevelLists.sectors.Count];
        contactingSectors[CurrentSector.sectorId] = 1;
        if (!SDL.Init(SDL.InitFlags.Video))
            throw new Exception($"SDL_Init failed: {SDL.GetError()}");
        if (!ShaderCross.Init())
            throw new Exception($"ShaderCross_Init failed: {SDL.GetError()}");
        IntPtr window = SDL.CreateWindow("SDL3 GPU", Width, Height, SDL.WindowFlags.Resizable);
        SDL.SetWindowRelativeMouseMode(window, true);
        IntPtr device = SDL.CreateGPUDevice(
        SDL.GPUShaderFormat.SPIRV | SDL.GPUShaderFormat.DXIL | SDL.GPUShaderFormat.MSL,
        debugMode: true,
        name: null
        );
        if (device == IntPtr.Zero || !SDL.ClaimWindowForGPUDevice(device, window))
            throw new Exception($"GPU Device setup failed: {SDL.GetError()}");
        IntPtr vertexShader = CompileHlslShader(device, VertexShaderHlsl, "VSMain", ShaderCross.ShaderStage.Vertex);
        IntPtr fragmentShader = CompileHlslShader(device, FragmentShaderHlsl, "FSMain", ShaderCross.ShaderStage.Fragment);
        var vertexBufferDescriptions = new[]
        {
new SDL.GPUVertexBufferDescription
{
Slot = 0,
Pitch = (uint)Marshal.SizeOf(typeof(Vertex)),
InputRate = SDL.GPUVertexInputRate.Vertex,
InstanceStepRate = 0
}
};
        var vertexAttributes = new[]
        {
new SDL.GPUVertexAttribute
{
Location = 0,
BufferSlot = 0,
Format = SDL.GPUVertexElementFormat.Float3,
Offset = 0
},
new SDL.GPUVertexAttribute
{
Location = 1,
BufferSlot = 0,
Format = SDL.GPUVertexElementFormat.Float3,
Offset = (uint)Marshal.SizeOf(typeof(Vector3))
},
new SDL.GPUVertexAttribute
{
Location = 2,
BufferSlot = 0,
Format = SDL.GPUVertexElementFormat.Float3,
Offset = (uint)(Marshal.SizeOf(typeof(Vector3)) * 2)
}
};
        var colorTargetDescriptions = new[]
        {
new SDL.GPUColorTargetDescription
{
Format = SDL.GetGPUSwapchainTextureFormat(device, window)
}
};
        GCHandle vbDescHandle = GCHandle.Alloc(vertexBufferDescriptions, GCHandleType.Pinned);
        GCHandle attrHandle = GCHandle.Alloc(vertexAttributes, GCHandleType.Pinned);
        GCHandle colorTargetsHandle = GCHandle.Alloc(colorTargetDescriptions, GCHandleType.Pinned);
        IntPtr pipeline;
        try
        {
            var pipelineInfo = new SDL.GPUGraphicsPipelineCreateInfo
            {
                VertexShader = vertexShader,
                FragmentShader = fragmentShader,
                PrimitiveType = SDL.GPUPrimitiveType.TriangleList,
                VertexInputState = new SDL.GPUVertexInputState
                {
                    VertexBufferDescriptions = vbDescHandle.AddrOfPinnedObject(),
                    NumVertexBuffers = (uint)vertexBufferDescriptions.Length,
                    VertexAttributes = attrHandle.AddrOfPinnedObject(),
                    NumVertexAttributes = (uint)vertexAttributes.Length
                },
                RasterizerState = new SDL.GPURasterizerState
                {
                    FillMode = SDL.GPUFillMode.Fill,
                    CullMode = SDL.GPUCullMode.None,
                    FrontFace = SDL.GPUFrontFace.CounterClockwise
                },
                DepthStencilState = new SDL.GPUDepthStencilState
                {
                    CompareOp = SDL.GPUCompareOp.LessOrEqual,
                    EnableDepthTest = true,
                    EnableDepthWrite = true
                },
                TargetInfo = new SDL.GPUGraphicsPipelineTargetInfo
                {
                    ColorTargetDescriptions = colorTargetsHandle.AddrOfPinnedObject(),
                    NumColorTargets = (uint)colorTargetDescriptions.Length,
                    DepthStencilFormat = SDL.GPUTextureFormat.D32Float,
                    HasDepthStencilTarget = true
                }
            };
            pipeline = SDL.CreateGPUGraphicsPipeline(device, pipelineInfo);
        }
        finally
        {
            vbDescHandle.Free();
            attrHandle.Free();
            colorTargetsHandle.Free();
        }
        uint vertexStride = (uint)Marshal.SizeOf(typeof(Vertex));
        uint vertexByteSize = (uint)TopLevelLists.vertices.Count * vertexStride;
        IntPtr vertexBuffer = SDL.CreateGPUBuffer(device, new SDL.GPUBufferCreateInfo
        {
            Usage = SDL.GPUBufferUsageFlags.Vertex,
            Size = vertexByteSize
        });
        uint indicesStride = sizeof(int);
        uint indicesByteSize = (uint)TopLevelLists.indices.Count * indicesStride;
        IntPtr indicesBuffer = SDL.CreateGPUBuffer(device, new SDL.GPUBufferCreateInfo
        {
            Usage = SDL.GPUBufferUsageFlags.Index,
            Size = indicesByteSize
        });
        const uint texSize = 128;
        const uint texLayers = 4;
        uint singleLayerByteSize = texSize * texSize * 4;
        uint totalTexByteSize = singleLayerByteSize * texLayers;
        IntPtr texture = SDL.CreateGPUTexture(device, new SDL.GPUTextureCreateInfo
        {
            Type = SDL.GPUTextureType.TextureType2DArray,
            Format = SDL.GPUTextureFormat.R8G8B8A8Unorm,
            Usage = SDL.GPUTextureUsageFlags.Sampler,
            Width = texSize,
            Height = texSize,
            LayerCountOrDepth = texLayers,
            NumLevels = 1
        });
        IntPtr sampler = SDL.CreateGPUSampler(device, new SDL.GPUSamplerCreateInfo
        {
            MinFilter = SDL.GPUFilter.Nearest,
            MagFilter = SDL.GPUFilter.Nearest,
            AddressModeU = SDL.GPUSamplerAddressMode.Repeat,
            AddressModeV = SDL.GPUSamplerAddressMode.Repeat
        });
        uint totalUploadSize = vertexByteSize + indicesByteSize + totalTexByteSize;
        IntPtr transferBuffer = SDL.CreateGPUTransferBuffer(device, new SDL.GPUTransferBufferCreateInfo
        {
            Usage = SDL.GPUTransferBufferUsage.Upload,
            Size = totalUploadSize
        });
        IntPtr mappedPtr = SDL.MapGPUTransferBuffer(device, transferBuffer, false);
        for (int i = 0; i < TopLevelLists.vertices.Count; i++)
        {
            Marshal.StructureToPtr(TopLevelLists.vertices[i], mappedPtr + (i * (int)vertexStride), fDeleteOld: false);
        }
        int[] indexArray = TopLevelLists.indices.ToArray();
        Marshal.Copy(indexArray, 0, mappedPtr + (int)vertexByteSize, indexArray.Length);
        string[] pngFiles =
        {
            Path.GetFullPath("assets/White.png"),
            Path.GetFullPath("assets/Green.png"),
            Path.GetFullPath("assets/Grey.png"),
            Path.GetFullPath("assets/Red.png")
        };
        IntPtr texBasePtr = mappedPtr + (int)(vertexByteSize + indicesByteSize);
        for (uint layer = 0; layer < texLayers; layer++)
        {
            IntPtr layerDestPtr = texBasePtr + (int)(layer * singleLayerByteSize);
            CopyPngToTransferBuffer(pngFiles[layer], layerDestPtr, (int)texSize, (int)texSize);
        }
        SDL.UnmapGPUTransferBuffer(device, transferBuffer);
        IntPtr uploadCmd = SDL.AcquireGPUCommandBuffer(device);
        IntPtr copyPass = SDL.BeginGPUCopyPass(uploadCmd);
        SDL.UploadToGPUBuffer(
        copyPass,
        new SDL.GPUTransferBufferLocation { TransferBuffer = transferBuffer, Offset = 0 },
        new SDL.GPUBufferRegion { Buffer = vertexBuffer, Offset = 0, Size = vertexByteSize },
        false
        );
        SDL.UploadToGPUBuffer(
        copyPass,
        new SDL.GPUTransferBufferLocation { TransferBuffer = transferBuffer, Offset = vertexByteSize },
        new SDL.GPUBufferRegion { Buffer = indicesBuffer, Offset = 0, Size = indicesByteSize },
        false
        );
        uint texBaseOffset = vertexByteSize + indicesByteSize;
        for (uint layer = 0; layer < texLayers; layer++)
        {
            SDL.UploadToGPUTexture(
            copyPass,
            new SDL.GPUTextureTransferInfo
            {
                TransferBuffer = transferBuffer,
                Offset = texBaseOffset + (layer * singleLayerByteSize)
            },
            new SDL.GPUTextureRegion
            {
                Texture = texture,
                Layer = layer,
                W = texSize,
                H = texSize,
                D = 1
            },
            false
            );
        }
        SDL.EndGPUCopyPass(copyPass);
        SDL.SubmitGPUCommandBuffer(uploadCmd);
        SDL.ReleaseGPUTransferBuffer(device, transferBuffer);
        uint depthWidth = Width;
        uint depthHeight = Height;
        IntPtr depthTexture = CreateDepthTexture(device, depthWidth, depthHeight);
        uint cameraDataSize = (uint)Marshal.SizeOf(typeof(CameraData));
        uint portalDataSize = (uint)Marshal.SizeOf(typeof(PortalData));
        uint sunBufferSize = (uint)Marshal.SizeOf(typeof(SunLightBuffer));
        IntPtr cameraUniformPtr = Marshal.AllocHGlobal((int)cameraDataSize);
        IntPtr portalUniformPtr = Marshal.AllocHGlobal((int)portalDataSize);
        IntPtr sunBufferPtr = Marshal.AllocHGlobal((int)sunBufferSize);
        float sunPitch = 50.0f;
        float sunYaw = -30.0f;
        Vector3 sunDirection = CalculateSunDirection(sunPitch, sunYaw);
        bool running = true;
        while (running)
        {
            while (SDL.PollEvent(out var ev))
            {
                if ((SDL.EventType)ev.Type == SDL.EventType.Quit)
                {
                    running = false;
                }
            }
            float dt = GetDeltaTime();
            SDLPlayerController.HandleMovement(dt);
            SDLPlayerController.SetCollision(contactingSectors, TopLevelLists.meshes, TopLevelLists.vertices, TopLevelLists.indices);
            SDL.GetWindowSizeInPixels(window, out int winW, out int winH);
            if (winW > 0 && winH > 0)
            {
                Camera3D.AspectRatio = winW / (float)winH;
            }
            SDLPlayerController.UpdateCamera();
            if (SDLPlayerController.QuitRequested)
            {
                running = false;
            }
            Array.Clear(contactingSectors, 0, contactingSectors.Length);
            CurrentSector = GetSectors(
            CurrentSector, TopLevelLists.contains, Sectors, ListOfSectorLists, contactingSectors,
            TopLevelLists.portals, TopLevelLists.sectors,
            Camera3D.Position, radius, check, TopLevelLists.planes
            );
            Array.Clear(visibleSectors, 0, visibleSectors.Length);
            GetPortals(
            CurrentSector, ListOfSectorLists, ArrayOfRectangles, visibleSectors,
            TopLevelLists.portals, planeDistance, TopLevelLists.planes,
            TopLevelLists.sectors, Sectors, OutEdgeVertices,
            Camera3D.Position, Camera3D.ViewProjectionMatrix,
            TopLevelLists.edges, TopLevelLists.lines,
            processEdges, temporaryEdges
            );
            IntPtr cmd = SDL.AcquireGPUCommandBuffer(device);
            if (SDL.WaitAndAcquireGPUSwapchainTexture(cmd, window, out IntPtr swapchainTex, out uint w, out uint h) && swapchainTex != IntPtr.Zero)
            {
                if (w != depthWidth || h != depthHeight)
                {
                    SDL.ReleaseGPUTexture(device, depthTexture);
                    depthWidth = w;
                    depthHeight = h;
                    depthTexture = CreateDepthTexture(device, depthWidth, depthHeight);
                }
                var cameraData = new CameraData { ViewProjection = Camera3D.ViewProjectionMatrix };
                Marshal.StructureToPtr(cameraData, cameraUniformPtr, fDeleteOld: false);
                SDL.PushGPUVertexUniformData(cmd, 0, cameraUniformPtr, cameraDataSize);
                var sunBuffer = new SunLightBuffer
                {
                    Direction = sunDirection,
                    Ambient = 0.35f,
                    Color = new Vector3(1.0f, 0.98f, 0.92f),
                    Intensity = 0.75f
                };
                Marshal.StructureToPtr(sunBuffer, sunBufferPtr, fDeleteOld: false);
                SDL.PushGPUFragmentUniformData(cmd, 0, sunBufferPtr, sunBufferSize);
                var colorTarget = new SDL.GPUColorTargetInfo
                {
                    Texture = swapchainTex,
                    ClearColor = new SDL.FColor { R = 0.1f, G = 0.1f, B = 0.12f, A = 1.0f },
                    LoadOp = SDL.GPULoadOp.Clear,
                    StoreOp = SDL.GPUStoreOp.Store
                };
                var depthTarget = new SDL.GPUDepthStencilTargetInfo
                {
                    Texture = depthTexture,
                    ClearDepth = 1.0f,
                    LoadOp = SDL.GPULoadOp.Clear,
                    StoreOp = SDL.GPUStoreOp.DontCare,
                    StencilLoadOp = SDL.GPULoadOp.DontCare,
                    StencilStoreOp = SDL.GPUStoreOp.DontCare
                };
                GCHandle depthTargetHandle = GCHandle.Alloc(depthTarget, GCHandleType.Pinned);
                IntPtr renderPass;
                try
                {
                    renderPass = SDL.BeginGPURenderPass(cmd, new[] { colorTarget }, 1, depthTargetHandle.AddrOfPinnedObject());
                }
                finally
                {
                    depthTargetHandle.Free();
                }
                SDL.BindGPUGraphicsPipeline(renderPass, pipeline);
                SDL.BindGPUVertexBuffers(renderPass, 0, new[]
                {
                    new SDL.GPUBufferBinding { Buffer = vertexBuffer, Offset = 0 }
                }, 1);
                SDL.BindGPUIndexBuffer(renderPass, new SDL.GPUBufferBinding
                {
                    Buffer = indicesBuffer,
                    Offset = 0
                }, SDL.GPUIndexElementSize.IndexElementSize32Bit);
                SDL.BindGPUFragmentSamplers(renderPass, 0, new[]
                {
                    new SDL.GPUTextureSamplerBinding { Texture = texture, Sampler = sampler }
                }, 1);
                for (int i = 0; i < visibleSectors.Length; i++)
                {
                    int rectCount = visibleSectors[i];
                    if (rectCount == 0) continue;
                    MeshMeta mesh = TopLevelLists.meshes[i];
                    int baseRectIndex = i * 32;
                    for (int r = 0; r < rectCount; r++)
                    {
                        var portalData = new PortalData
                        {
                            PortalRect = ArrayOfRectangles[baseRectIndex + r]
                        };
                        Marshal.StructureToPtr(portalData, portalUniformPtr, fDeleteOld: false);
                        SDL.PushGPUVertexUniformData(cmd, 1, portalUniformPtr, portalDataSize);
                        SDL.DrawGPUIndexedPrimitives(
                        renderPass,
                        numIndices: (uint)mesh.indicesCount,
                        numInstances: 1,
                        firstIndex: (uint)mesh.indicesStartIndex,
                        vertexOffset: 0,
                        firstInstance: 0
                        );
                    }
                }
                SDL.EndGPURenderPass(renderPass);
            }
            SDL.SubmitGPUCommandBuffer(cmd);
        }
        Marshal.FreeHGlobal(cameraUniformPtr);
        Marshal.FreeHGlobal(portalUniformPtr);
        Marshal.FreeHGlobal(sunBufferPtr);
        SDL.ReleaseGPUTexture(device, depthTexture);
        SDL.ReleaseGPUSampler(device, sampler);
        SDL.ReleaseGPUTexture(device, texture);
        SDL.ReleaseGPUBuffer(device, indicesBuffer);
        SDL.ReleaseGPUBuffer(device, vertexBuffer);
        SDL.ReleaseGPUGraphicsPipeline(device, pipeline);
        SDL.ReleaseGPUShader(device, vertexShader);
        SDL.ReleaseGPUShader(device, fragmentShader);
        SDL.ReleaseWindowFromGPUDevice(device, window);
        SDL.DestroyGPUDevice(device);
        SDL.DestroyWindow(window);
        ShaderCross.Quit();
        SDL.Quit();
    }
}