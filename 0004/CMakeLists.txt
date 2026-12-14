cmake_minimum_required(VERSION 3.16)
project(CGAssignment4 LANGUAGES CXX)

find_package(SDL2 REQUIRED CONFIG)

add_library(bezier src/Utils.cpp src/WindowsApp.cpp)
target_include_directories(bezier PUBLIC src)
target_compile_features(bezier PUBLIC cxx_std_11)
target_link_libraries(bezier PUBLIC SDL2::SDL2)

add_executable(CGAssignment4 src/main.cpp)
if(TARGET SDL2::SDL2main)
    target_link_libraries(CGAssignment4 PRIVATE SDL2::SDL2main)
endif()
target_link_libraries(CGAssignment4 PRIVATE bezier)

include(CTest)
if(BUILD_TESTING)
    add_executable(bezier_tests tests/bezier_tests.cpp)
    target_include_directories(bezier_tests SYSTEM PRIVATE ../0000/deps)
    target_link_libraries(bezier_tests PRIVATE bezier)
    add_test(NAME bezier COMMAND bezier_tests)
endif()
