#pragma once

#include "Utils.h"
#ifdef __has_include
#if __has_include(<SDL2/SDL.h>)
#include <SDL2/SDL.h>
#else
#include <SDL.h>
#endif
#else
#include <SDL2/SDL.h>
#endif

class WindowsApp {
public:
    enum { width = 800, height = 600, steps = 1000 };

    bool processEvent(const SDL_Event& event);
    bool generating() const { return step >= 0; }
    const char* title() const;
    void advance(int samples);
    void draw(SDL_Renderer* renderer) const;

private:
    BezierCurve curve;
    BezierCurve::Method method = BezierCurve::Method::Bernstein;
    bool antialias = true;
    int step = -1;
    Point2D previous{0, 0};
    StrokeBuffer strokes{width, height};
};
