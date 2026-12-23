// The functions of the library in Rust. The build writes this header together with the library, so it isn't in the repository.
#if __has_include("../../../../build/core/IELTSCoreFFI.h")
#include "../../../../build/core/IELTSCoreFFI.h"
#else
#error The core library is missing. Run "make core" in the folder of the repository, and then build again.
#endif
