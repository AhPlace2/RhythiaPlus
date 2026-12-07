@echo off
rem For graphics cards that show no notes or a flickering picture: draws with OpenGL instead of Vulkan or Direct3D
start "" "%~dp0RhythiaPlus.exe" --rendering-method gl_compatibility --rendering-driver opengl3 %*
