import Metal
let device = MTLCreateSystemDefaultDevice()
print("Metal device:", device?.name ?? "none")
if let d = device { print("Unified memory:", d.hasUnifiedMemory, " max threads:", d.maxThreadsPerThreadgroup) }
