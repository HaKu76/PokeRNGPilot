# CI installs Dolphin after the portable build. Refresh existing local installs only.
if(EXISTS "dist/Dolphin/Dolphin.exe")
  configure_file("${CMAKE_CURRENT_LIST_DIR}/../scripts/dolphin.lua"
                 "${CMAKE_CURRENT_LIST_DIR}/../dist/Dolphin/Sys/Scripts/_Pilot.lua" COPYONLY)
endif()
