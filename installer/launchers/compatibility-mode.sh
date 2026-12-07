#!/bin/sh
# For graphics cards that show no notes or a flickering picture: draws with OpenGL instead of Vulkan
exec "$(dirname "$(readlink -f "$0")")/RhythiaPlus.x86_64" --rendering-method gl_compatibility --rendering-driver opengl3 "$@"
