cmake_minimum_required(VERSION 3.21)
project(MeowRealLlamaWasm C CXX)
if(NOT EMSCRIPTEN)
  message(FATAL_ERROR "This project requires Emscripten (emcmake cmake).")
endif()
# Emscripten's toolchain reports CMAKE_SYSTEM_PROCESSOR=x86 unless told otherwise. ggml then
# prints "Unknown CPU architecture" and compiles GGML_CPU_GENERIC: the hand-written WebAssembly
# SIMD kernels (ggml-cpu/arch/wasm/quants.c, Q4/Q5/Q8/K-quant dot products) are left out.
# The build must pass -DEMSCRIPTEN_SYSTEM_PROCESSOR=wasm32 to select the SIMD kernels.
if(NOT CMAKE_SYSTEM_PROCESSOR MATCHES "wasm")
  message(FATAL_ERROR "Configure with -DEMSCRIPTEN_SYSTEM_PROCESSOR=wasm32 (got '${CMAKE_SYSTEM_PROCESSOR}'); "
    "otherwise ggml falls back to generic scalar kernels. Use a fresh build directory after changing it.")
endif()
if(NOT EXISTS "${MEOWREAL_LLAMA_SOURCE}/CMakeLists.txt")
  message(FATAL_ERROR "Pinned llama.cpp source missing")
endif()
set(LLAMA_WASM_MEM64 OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_HTML OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_SERVER OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_TOOLS OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_COMMON OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_APP OFF CACHE BOOL "" FORCE)
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(LLAMA_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
set(GGML_OPENMP OFF CACHE BOOL "" FORCE)
set(GGML_NATIVE OFF CACHE BOOL "" FORCE)
set(GGML_CUDA OFF CACHE BOOL "" FORCE)
set(GGML_VULKAN OFF CACHE BOOL "" FORCE)
# No compiler launcher: ccache is optional upstream, and its "not found" status line contains
# "Warning:", which Visual Studio's Exec task reports as a build warning.
set(GGML_CCACHE OFF CACHE BOOL "" FORCE)
# ggml assertions embed __FILE__ even in Release. Keep local checkout paths out of the web asset.
file(REAL_PATH "${MEOWREAL_LLAMA_SOURCE}" _meowreal_llama_root)
add_compile_options(
  "-ffile-prefix-map=${_meowreal_llama_root}=llama.cpp"
  "-ffile-prefix-map=${CMAKE_BINARY_DIR}=build"
  "-ffile-prefix-map=${CMAKE_CURRENT_SOURCE_DIR}=taco-wasm")
# Preserve llama.cpp's loader error handling for incompatible or incomplete GGUF files.
add_compile_options("$<$<COMPILE_LANGUAGE:CXX>:-fexceptions>")
add_link_options(-fexceptions)
add_subdirectory("${MEOWREAL_LLAMA_SOURCE}" "${CMAKE_BINARY_DIR}/llama-src")
# wasm32 has a 32-bit size_t, so two llama.cpp constants written for 64-bit hosts truncate to 0
# (-Wconstant-conversion). Both were checked at the pinned tag b11878 before silencing them here:
#  - src/llama-quant.cpp:44 LLAMA_QUANT_MAX_BUF_SIZE (8 GiB) is only used by llama_model_quantize,
#    which this runtime neither exports nor calls; at 0 it would still work one row per slab.
#  - src/llama-model-loader.cpp:1104 auto_min_size (4 GiB) would mark every TENSOR_READ_LAZY tensor
#    for lazy reading in LLAMA_LAZY_MODE_AUTO. meowreal_llama.cpp sets LLAMA_LAZY_MODE_OFF, so the
#    comparison is never reached (and a 32-bit heap cannot hold a 4 GiB tensor anyway).
# Re-check both files whenever the pinned llama.cpp revision changes.
set_source_files_properties(
  "${MEOWREAL_LLAMA_SOURCE}/src/llama-quant.cpp"
  "${MEOWREAL_LLAMA_SOURCE}/src/llama-model-loader.cpp"
  TARGET_DIRECTORY llama
  PROPERTIES COMPILE_OPTIONS "-Wno-constant-conversion")

# ggml's WebAssembly q8_0/q8_1 activation quantizers (arch/wasm/quants.c at b11878) convert with
# wasm_i32x4_trunc_sat_f32x4 alone, i.e. they truncate toward zero. The generic reference and the
# x86/ARM paths round to nearest, and the same file's q8_K quantizer already calls
# wasm_f32x4_nearest first. Measured on 4096-wide rows: truncation doubles the activation error
# (0.033 vs 0.017) and raises the Q8_0 matmul error by about 38%; K-quant models are not affected.
# The fix compiles a copy of that one file from the build tree with wasm_f32x4_nearest added; the
# llama.cpp checkout stays untouched. If upstream changes these lines, configuration stops so the
# copy is re-checked instead of silently diverging.
set(_meowreal_wasm_quants "${_meowreal_llama_root}/ggml/src/ggml-cpu/arch/wasm/quants.c")
file(READ "${_meowreal_wasm_quants}" _meowreal_quants_text)
set(_meowreal_truncating "const v128_t vi = wasm_i32x4_trunc_sat_f32x4(v);")
# No trailing ";" in the pattern: CMake would split each match into two list items.
string(REGEX MATCHALL "const v128_t vi = wasm_i32x4_trunc_sat_f32x4\\(v\\)" _meowreal_hits "${_meowreal_quants_text}")
list(LENGTH _meowreal_hits _meowreal_hit_count)
if(_meowreal_hit_count EQUAL 0 AND _meowreal_quants_text MATCHES "trunc_sat_f32x4\\(wasm_f32x4_nearest\\(v\\)\\)")
  message(STATUS "MeowReal: upstream wasm q8_0/q8_1 quantizers already round to nearest; no copy needed")
elseif(NOT _meowreal_hit_count EQUAL 2)
  message(FATAL_ERROR "MeowReal: expected 2 truncating q8 conversions in ${_meowreal_wasm_quants}, "
    "found ${_meowreal_hit_count}. The pinned llama.cpp source changed; re-check the q8 rounding fix in build/taco-wasm/CMakeLists.txt.")
else()
  string(REPLACE "${_meowreal_truncating}"
    "const v128_t vi = wasm_i32x4_trunc_sat_f32x4(wasm_f32x4_nearest(v)); /* MeowReal: round to nearest */"
    _meowreal_quants_text "${_meowreal_quants_text}")
  foreach(_meowreal_header quants.h ggml-cpu-impl.h)
    set(_meowreal_include "#include \"../../${_meowreal_header}\"")
    string(FIND "${_meowreal_quants_text}" "${_meowreal_include}" _meowreal_at)
    if(_meowreal_at EQUAL -1)
      message(FATAL_ERROR "MeowReal: ${_meowreal_wasm_quants} no longer includes ../../${_meowreal_header}; re-check the q8 rounding fix.")
    endif()
    string(REPLACE "${_meowreal_include}"
      "#include \"${_meowreal_llama_root}/ggml/src/ggml-cpu/${_meowreal_header}\""
      _meowreal_quants_text "${_meowreal_quants_text}")
  endforeach()
  set(_meowreal_quants_copy "${CMAKE_BINARY_DIR}/meowreal-ggml/wasm-quants-round-nearest.c")
  file(WRITE "${_meowreal_quants_copy}.tmp" "${_meowreal_quants_text}")
  file(COPY_FILE "${_meowreal_quants_copy}.tmp" "${_meowreal_quants_copy}" ONLY_IF_DIFFERENT)
  get_target_property(_meowreal_cpu_sources ggml-cpu SOURCES)
  set(_meowreal_replaced 0)
  set(_meowreal_new_sources "")
  foreach(_meowreal_source IN LISTS _meowreal_cpu_sources)
    if(_meowreal_source MATCHES "arch/wasm/quants\\.c$")
      list(APPEND _meowreal_new_sources "${_meowreal_quants_copy}")
      math(EXPR _meowreal_replaced "${_meowreal_replaced} + 1")
    else()
      list(APPEND _meowreal_new_sources "${_meowreal_source}")
    endif()
  endforeach()
  if(NOT _meowreal_replaced EQUAL 1)
    message(FATAL_ERROR "MeowReal: ggml-cpu does not compile arch/wasm/quants.c (${_meowreal_replaced} matches); re-check the q8 rounding fix.")
  endif()
  set_property(TARGET ggml-cpu PROPERTY SOURCES "${_meowreal_new_sources}")
  message(STATUS "MeowReal: wasm q8_0/q8_1 quantizers compiled with round-to-nearest")
endif()
add_executable(meowreal-llama meowreal_llama.cpp)
target_link_libraries(meowreal-llama PRIVATE llama)
target_include_directories(meowreal-llama PRIVATE "${MEOWREAL_LLAMA_SOURCE}/include")
set_target_properties(meowreal-llama PROPERTIES OUTPUT_NAME "meowreal-llama" SUFFIX ".mjs")
target_link_options(meowreal-llama PRIVATE
  # The default stack overflowed while reserving the SmolLM2 graph on wasm32.
  "-sSTACK_SIZE=5242880"
  "-lworkerfs.js" "-sFORCE_FILESYSTEM=1"
  "-sMODULARIZE=1" "-sEXPORT_ES6=1" "-sENVIRONMENT=web,worker"
  "-sALLOW_MEMORY_GROWTH=1" "-sMAXIMUM_MEMORY=2147483648" "-sFILESYSTEM=1" "-sNO_EXIT_RUNTIME=1"
  "-sEXPORTED_RUNTIME_METHODS=['FS','ccall','cwrap']"
  "-sEXPORTED_FUNCTIONS=['_malloc','_free','_meowreal_llama_load','_meowreal_llama_unload','_meowreal_llama_step','_meowreal_llama_prompt']")
