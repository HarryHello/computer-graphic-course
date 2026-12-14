#include "WindowsApp.h"

#include <cmath>

const char* WindowsApp::title() const {
    if (method == BezierCurve::Method::Bernstein)
        return antialias ? "CGAssignment4 | Bernstein | AA on" : "CGAssignment4 | Bernstein | AA off";
    return antialias ? "CGAssignment4 | de Casteljau | AA on" : "CGAssignment4 | de Casteljau | AA off";
}

bool WindowsApp::processEvent(const SDL_Event& event) {
    if (event.type == SDL_QUIT) return false;
    if (event.type == SDL_MOUSEBUTTONDOWN && event.button.button == SDL_BUTTON_LEFT && !generating())
        curve.addControlPoints(event.button.x, event.button.y);
    if (event.type != SDL_KEYDOWN || event.key.repeat) return true;

    switch (event.key.keysym.sym) {
    case SDLK_ESCAPE: return false;
    case SDLK_c:
        curve.clearControlPoints();
        strokes.clear();
        step = -1;
        break;
    case SDLK_a:
        antialias = !antialias;
        break;
    case SDLK_1:
    case SDLK_2:
        if (!generating())
            method = event.key.keysym.sym == SDLK_1 ? BezierCurve::Method::Bernstein
                                                     : BezierCurve::Method::Casteljau;
        break;
    case SDLK_g:
        if (!generating() && curve.controlPoints().size() >= 3) {
            step = 0;
            previous = curve.evaluate(0, method);
            strokes.addSegment(previous, previous);
        }
        break;
    }
    return true;
}

void WindowsApp::advance(int samples) {
    while (generating() && samples-- > 0) {
        const Point2D point = curve.evaluate(double(++step) / steps, method);
        strokes.addSegment(previous, point);
        previous = point;
        if (step == steps) {
            step = -1;
            curve.clearControlPoints();
        }
    }
}

static void drawPolygon(SDL_Renderer* renderer, const BezierCurve::Points& row, SDL_Color color) {
    SDL_SetRenderDrawColor(renderer, color.r, color.g, color.b, 255);
    SDL_Point last{};
    for (std::size_t i = 0; i < row.size(); ++i) {
        SDL_Point p{int(std::lround(row[i].x)), int(std::lround(row[i].y))};
        if (i) SDL_RenderDrawLine(renderer, last.x, last.y, p.x, p.y);
        SDL_Rect marker{p.x - 3, p.y - 3, 7, 7};
        SDL_RenderFillRect(renderer, &marker);
        last = p;
    }
}

void WindowsApp::draw(SDL_Renderer* renderer) const {
    SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
    SDL_RenderClear(renderer);
    drawPolygon(renderer, curve.controlPoints(), {255, 48, 48, 255});
    if (generating()) {
        // Draw interpolation levels once per displayed frame, independently
        // of which evaluator supplies the white curve.
        static const SDL_Color colors[] = {
            {55, 235, 120, 255}, {255, 170, 35, 255}, {64, 190, 255, 255},
            {255, 90, 180, 255}, {180, 125, 255, 255}
        };
        auto row = curve.controlPoints();
        int level = 0;
        while (row.size() > 2) {
            BezierCurve::interpolateLevel(row, double(step) / steps);
            drawPolygon(renderer, row, colors[level++ % (sizeof(colors) / sizeof(colors[0]))]);
        }
    }

    SDL_SetRenderDrawBlendMode(renderer, SDL_BLENDMODE_BLEND);
    for (int index : strokes.pixels()) {
        const Uint8 alpha = strokes.alpha(index, antialias);
        if (!alpha) continue;
        SDL_SetRenderDrawColor(renderer, 255, 255, 255, alpha);
        SDL_RenderDrawPoint(renderer, index % width, index / width);
    }
}
