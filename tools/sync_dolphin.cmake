# CI installs Dolphin after the portable build. Refresh existing local installs only.
if(EXISTS "dist/Dolphin/Dolphin.exe")
  configure_file("${CMAKE_CURRENT_LIST_DIR}/../scripts/dolphin.lua"
                 "${CMAKE_CURRENT_LIST_DIR}/../dist/Dolphin/Sys/Scripts/_Pilot.lua" COPYONLY)
  # Colosseum can trip the widescreen heuristic. Keep explicit user modes.
  set(colo "dist/Dolphin/Sys/GameSettings/GC6.ini")
  if(EXISTS "${colo}")
    file(READ "${colo}" settings)
    if(NOT settings MATCHES "SuggestedAspectRatio[ \t]*=")
      string(REPLACE "[Video_Settings]" "[Video_Settings]\nSuggestedAspectRatio = 2" settings "${settings}")
      file(WRITE "${colo}" "${settings}")
    endif()
  endif()
endif()
