cmake_minimum_required(VERSION 3.20)
project(PokeRNGPilot LANGUAGES C CXX)
set(CMAKE_CXX_STANDARD 20)
include(CTest)
add_library(prk STATIC vendor/prk/gen3id_bridge.cpp vendor/prk/Core/Gen3/Generators/IDGenerator3.cpp vendor/prk/Core/Parents/Filters/IDFilter.cpp)
target_include_directories(prk PUBLIC vendor/prk)
add_executable(parity tests/id3_native_test.cpp)
target_link_libraries(parity PRIVATE prk)
target_compile_options(parity PRIVATE $<IF:$<CXX_COMPILER_ID:MSVC>,/UNDEBUG,-UNDEBUG>)
add_test(NAME id3 COMMAND parity)
include(FetchContent)
set(LIBMGBA_ONLY ON)
set(M_CORE_GB OFF)
FetchContent_Declare(mgba URL https://codeload.github.com/mgba-emu/mgba/tar.gz/refs/tags/0.10.5
 URL_HASH SHA256=91D6FBD32ABCBDF030D58D3F562DE25EBBC9D56040D513FF8E5C19BEE9DACF14)

FetchContent_Declare(lua URL https://www.lua.org/ftp/lua-5.4.8.tar.gz
 URL_HASH SHA256=4F18DDAE154E793E46EEAB727C59EF1C0C0C2B744E7B94219710D76F530629AE)
FetchContent_MakeAvailable(lua)
file(GLOB lua_files "${lua_SOURCE_DIR}/src/*.c")
list(REMOVE_ITEM lua_files "${lua_SOURCE_DIR}/src/lua.c" "${lua_SOURCE_DIR}/src/luac.c")
add_library(pilot_lua STATIC ${lua_files})
target_include_directories(pilot_lua PUBLIC "${lua_SOURCE_DIR}/src")
set(ENABLE_SCRIPTING ON)
set(USE_LUA OFF)
set(LUA_INCLUDE_DIR "${lua_SOURCE_DIR}/src" CACHE PATH "")
set(LUA_LIBRARY pilot_lua CACHE STRING "")
FetchContent_MakeAvailable(mgba)
target_link_libraries(mgba pilot_lua)
if(MSVC)
 target_compile_options(mgba PRIVATE /Zc:preprocessor /std:c11)
endif()
add_executable(pilot src/main.cpp)
target_link_libraries(pilot PRIVATE prk mgba pilot_lua)
target_compile_definitions(pilot PRIVATE $<TARGET_PROPERTY:mgba,COMPILE_DEFINITIONS>)

file(GLOB_RECURSE PF3_SOURCES CONFIGURE_DEPENDS vendor/pf3/Core/*.cpp)
add_library(pilot_pf3 SHARED src/encounters.cpp src/ds_encounters.cpp ${PF3_SOURCES})
target_compile_features(pilot_pf3 PRIVATE cxx_std_23)
target_include_directories(pilot_pf3 PRIVATE vendor/pf3)
if(MSVC)
 target_compile_options(pilot_pf3 PRIVATE /bigobj /utf-8 /constexpr:steps10000000)
endif()
add_library(pilot_live SHARED src/session_audio.cpp src/live.cpp src/capture.cpp src/script.c "${mgba_SOURCE_DIR}/src/script/engines/lua.c")
target_compile_options(pilot_live PRIVATE "$<$<COMPILE_LANGUAGE:C>:/std:c11>" /Zc:preprocessor)
target_link_libraries(pilot_live PRIVATE ole32 prk mgba pilot_lua)
target_compile_definitions(pilot_live PRIVATE $<TARGET_PROPERTY:mgba,COMPILE_DEFINITIONS>)
set_target_properties(pilot_live PROPERTIES OUTPUT_NAME pilot_desktop)
if(WIN32)
  set(CSC "$ENV{WINDIR}/Microsoft.NET/Framework64/v4.0.30319/csc.exe")
  file(GLOB guide_files CONFIGURE_DEPENDS RELATIVE "${CMAKE_SOURCE_DIR}/assets/guides" "assets/guides/*/*.png")
  if(NOT guide_files)
    message(FATAL_ERROR "Missing guide images")
  endif()
  set(guide_args "")
  foreach(guide IN LISTS guide_files)
    string(APPEND guide_args "/resource:\"assets/guides/${guide}\",guides/${guide}\n")
  endforeach()
  file(GENERATE OUTPUT "${CMAKE_BINARY_DIR}/guides.rsp" CONTENT "${guide_args}")
  add_custom_target(desktop ALL
    COMMAND "${CMAKE_COMMAND}" -E copy_if_different "${mgba_SOURCE_DIR}/res/nointro.dat" "$<TARGET_FILE_DIR:pilot_live>/nointro.dat"
    COMMAND "${CSC}" "@${CMAKE_BINARY_DIR}/guides.rsp" /nologo /resource:CREDITS.md,credits /reference:System.IO.Compression.dll /target:winexe /platform:x64 /optimize+ "/define:$<IF:$<CONFIG:Debug>,DEBUG,RELEASE>"
      /win32icon:assets\\PokeRNGPilot.ico "/out:$<TARGET_FILE_DIR:pilot_live>/PokeRNGPilot.exe"
      src\\StarterPlan.cs src\\Tracker.cs src\\TrackerDex.cs src\\TrackerOptions.cs src\\TrackerInput.cs src\\Field.cs src\\DsIds.cs src\\DsField.cs src\\Cube.cs src\\PfTools.cs src\\Battle.cs src\\Pairs.cs src\\PartyReader.cs src\\CtrTimeFinder.cs src\\CtrAutomationRpc.cs src\\CtrTimeline.cs src\\CtrStarter.cs src\\CtrStarterForm.cs src\\CtrStorage.cs src\\Native.cs src\\Platinum.cs src\\Starter.cs src\\Guide.cs src\\UI.cs src\\RomCheck.cs src\\Library.cs src\\SaveManager.cs src\\CubeSaves.cs src\\Modules.cs src\\Calculator.cs src\\Program.cs src\\Pilot.cs src\\Controls.cs src\\Emulator.cs
      src\\DsRoam.cs src\\DsRoamStates.cs
    WORKING_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}" VERBATIM)
  add_dependencies(desktop pilot_live pilot_pf3)
endif()


if(WIN32)
  set(copy_tree copy_directory)
  if(CMAKE_VERSION VERSION_GREATER_EQUAL 3.26)
    set(copy_tree copy_directory_if_different)
  endif()
  if(MSVC)
    set(CMAKE_INSTALL_SYSTEM_RUNTIME_LIBS_SKIP TRUE)
    include(InstallRequiredSystemLibraries)
  endif()
  add_custom_target(portable
    COMMAND "${CMAKE_COMMAND}" -E make_directory "${CMAKE_SOURCE_DIR}/dist"
    COMMAND "${CMAKE_COMMAND}" -E copy_if_different "$<TARGET_FILE_DIR:pilot_live>/PokeRNGPilot.exe" "$<TARGET_FILE:pilot_live>" "$<TARGET_FILE:pilot_pf3>" "$<TARGET_FILE_DIR:pilot_live>/nointro.dat" ${CMAKE_INSTALL_SYSTEM_RUNTIME_LIBS} "${CMAKE_SOURCE_DIR}/dist"
    COMMAND "${CMAKE_COMMAND}" -P tools/copy_assets.cmake
    COMMAND "${CMAKE_COMMAND}" -E ${copy_tree} scripts dist/scripts
    COMMAND "${CMAKE_COMMAND}" -P tools/sync_dolphin.cmake
    COMMAND "${CMAKE_COMMAND}" -E ${copy_tree} licenses dist/licenses

    WORKING_DIRECTORY "${CMAKE_SOURCE_DIR}" VERBATIM)
  add_dependencies(portable desktop)
endif()

add_executable(capture_check "${lua_SOURCE_DIR}/src/lua.c")
target_link_libraries(capture_check PRIVATE pilot_lua)
add_test(NAME capture COMMAND capture_check tests/g4g5_capture_rng.test.lua WORKING_DIRECTORY "${CMAKE_SOURCE_DIR}/scripts/capture")

add_test(NAME starter COMMAND capture_check tests/starter.lua WORKING_DIRECTORY "${CMAKE_SOURCE_DIR}")
