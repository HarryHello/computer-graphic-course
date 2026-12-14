#pragma once

#include <cstdint>
#include <vector>

struct Point2D {
    double x, y;

    Point2D(double x, double y) : x(x), y(y) {}

    Point2D operator*(double w) const { return {x * w, y * w}; }
    Point2D operator+(const Point2D& p) const { return {x + p.x, y + p.y}; }
    Point2D& operator+=(const Point2D& p) {
        x += p.x;
        y += p.y;
        return *this;
    }

    static Point2D lerp(const Point2D& a, const Point2D& b, double t) {
        return a * (1 - t) + b * t;
    }
};

class BezierCurve {
public:
    using Points = std::vector<Point2D>;
    enum class Method { Bernstein, Casteljau };

    // Both evaluators take a nonempty control polygon and t in [0, 1].
    static Point2D basicTask(const Points& points, double t);
    static Point2D improvementTask(const Points& points, double t);

    void addControlPoints(int x, int y) { controls.emplace_back(x, y); }
    const Points& controlPoints() const { return controls; }
    void clearControlPoints() { controls.clear(); }
    Point2D evaluate(double t, Method method) const;

    // Move from left to right so the right neighbor is still from the old row.
    static void interpolateLevel(Points& row, double t);

private:
    Points controls;
};

// A single coverage buffer holds all completed curves and the current stroke.
class StrokeBuffer {
public:
    StrokeBuffer(int width, int height);
    void clear();
    void addSegment(Point2D a, Point2D b);
    std::uint8_t alpha(int index, bool antialias) const;
    const std::vector<int>& pixels() const { return touched; }

private:
    int width, height;
    std::vector<std::uint8_t> coverage;
    std::vector<int> touched;
};
