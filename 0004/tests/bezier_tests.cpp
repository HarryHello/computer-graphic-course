#define SDL_MAIN_HANDLED
#include "WindowsApp.h"
#define STB_IMAGE_WRITE_IMPLEMENTATION
#include "stb_image_write.h"

#include <algorithm>
#include <cmath>
#include <iostream>
#include <stdexcept>
#include <string>

using Points = BezierCurve::Points;
const Points loop{{70,475}, {775,410}, {680,35}, {120,35}, {25,410}, {730,475}};

static void check(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}

static double distance(Point2D a, Point2D b) {
    return std::hypot(a.x - b.x, a.y - b.y);
}

static void testMath() {
    const Points quadratic{{0,0}, {1,2}, {3,0}};
    for (auto evaluate : {BezierCurve::basicTask, BezierCurve::improvementTask}) {
        check(distance(evaluate(quadratic, 0.5), {1.25,1}) < 1e-12, "subpixel midpoint");
        check(distance(evaluate(loop, 0), loop.front()) == 0, "start");
        check(distance(evaluate(loop, 1), loop.back()) == 0, "end");
        check(distance(evaluate(loop, 0.5), {400,179.6875}) < 1e-10, "loop midpoint");
        check(distance(evaluate({{2,3}}, 0.2), {2,3}) == 0, "single point");
        check(distance(evaluate(Points(10, {5,6}), 0.7), {5,6}) < 1e-12, "coincident points");
    }
    Points line;
    for (int i = 0; i <= 1200; ++i) line.emplace_back(i, 2 * i);
    check(distance(BezierCurve::basicTask(line, 0.5), {600,1200}) < 1e-9, "high degree");

    double maxError = 0;
    for (int i = 0; i <= WindowsApp::steps; ++i) {
        const double t = double(i) / WindowsApp::steps;
        const double error = distance(BezierCurve::basicTask(loop, t),
                                      BezierCurve::improvementTask(loop, t));
        check(error < 1e-9, "evaluators disagree");
        maxError = std::max(maxError, error);
    }
    std::cout << "Max position difference (px): " << maxError << '\n';
}

static void testStroke() {
    StrokeBuffer stroke(10, 10);
    stroke.addSegment({-1,3}, {11,3});
    check(stroke.alpha(30, true) == 255 && stroke.alpha(59, true) == 128, "edge coverage");
    check(stroke.alpha(59, false) == 255 && stroke.alpha(60, true) == 0, "threshold");
    stroke.addSegment({11,3}, {-1,3});
    check(stroke.pixels().size() == 50 && stroke.alpha(59, true) == 128, "double counting");
    stroke.clear();
    stroke.addSegment({0,0}, {0,0});
    check(stroke.alpha(0, true) == 255 && stroke.alpha(30, true) == 0, "clear and point");
}

static void key(WindowsApp& app, SDL_Keycode code) {
    SDL_Event event{};
    event.type = SDL_KEYDOWN;
    event.key.keysym.sym = code;
    app.processEvent(event);
}

static void click(WindowsApp& app, Point2D p) {
    SDL_Event event{};
    event.type = SDL_MOUSEBUTTONDOWN;
    event.button.button = SDL_BUTTON_LEFT;
    event.button.x = int(p.x);
    event.button.y = int(p.y);
    app.processEvent(event);
}

static void testFrames(SDL_Surface* surface, SDL_Renderer* renderer, const std::string& dir) {
    WindowsApp app;
    const int w = app.width, h = app.height;
    auto render = [&](const char* name, bool grayscale) {
        app.draw(renderer);
        SDL_RenderPresent(renderer);
        auto* data = static_cast<unsigned char*>(surface->pixels);
        if (!dir.empty()) {
            const auto path = dir + "/" + name + ".png";
            check(stbi_write_png(path.c_str(), w, h, 4, data, surface->pitch), "write PNG");
        }
        std::vector<unsigned char> red;
        for (int y = 0; y < h; ++y)
            for (int x = 0; x < w; ++x) {
                const auto* pixel = data + y * surface->pitch + 4 * x;
                if (grayscale)
                    check(pixel[0] == pixel[1] && pixel[1] == pixel[2], "unexpected color");
                red.push_back(pixel[0]);
            }
        return red;
    };

    click(app, loop[0]);
    click(app, loop[1]);
    key(app, SDLK_g);
    check(!app.generating(), "too few controls");
    key(app, SDLK_c);
    key(app, SDLK_a);
    std::vector<unsigned char> reference;
    for (auto mode : {SDLK_1, SDLK_2}) {
        key(app, mode);
        for (auto p : loop) click(app, p);
        key(app, SDLK_g);
        check(app.generating(), "start generation");
        app.advance(mode == SDLK_1 ? 300 : 750);
        render(mode == SDLK_1 ? "bernstein-030" : "casteljau-075", false);
        app.advance(app.steps);
        check(!app.generating(), "finish generation");
        const auto frame = render(mode == SDLK_1 ? "bernstein" : "casteljau", true);
        check(frame[475*w+70] == 255 && frame[475*w+730] == 255, "rendered endpoints");
        check(std::count(frame.begin(), frame.end(), 255) > 4000, "curve length");
        if (mode == SDLK_1) {
            reference = frame;
            key(app, SDLK_a);
            const auto smooth = render("antialias", true);
            const auto partial = [](unsigned char c) { return c > 0 && c < 255; };
            const auto count = std::count_if(smooth.begin(), smooth.end(), partial);
            check(count > 0 && std::none_of(frame.begin(), frame.end(), partial), "AA toggle");
            std::cout << "Intermediate intensities (pixels): " << count << '\n';
            key(app, SDLK_a);
        } else {
            check(reference == frame, "raster results disagree");
        }
        key(app, SDLK_c);
    }
}

int main(int argc, char** argv) {
    SDL_Surface* surface = SDL_CreateRGBSurfaceWithFormat(0, WindowsApp::width,
        WindowsApp::height, 32, SDL_PIXELFORMAT_RGBA32);
    SDL_Renderer* renderer = surface ? SDL_CreateSoftwareRenderer(surface) : nullptr;
    int result = 0;
    try {
        check(renderer != nullptr, SDL_GetError());
        testMath();
        testStroke();
        testFrames(surface, renderer, argc > 1 ? argv[1] : "");
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        result = 1;
    }
    SDL_DestroyRenderer(renderer);
    SDL_FreeSurface(surface);
    return result;
}
