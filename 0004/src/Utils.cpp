#include "Utils.h"

#include <algorithm>
#include <cmath>
#include <stdexcept>

Point2D BezierCurve::basicTask(const Points& points, double t) {
    if (points.empty())
        throw std::invalid_argument("Missing control points");
    if (t <= 0) return points.front();
    if (t >= 1) return points.back();

    // Start at a maximum Bernstein basis value. Relative weights stay <= 1,
    // even when (1-t)^n would underflow. Normalize using sum B_i = 1.
    const int n = static_cast<int>(points.size()) - 1;
    const int peak = std::min(n, static_cast<int>((n + 1) * t));
    Point2D sum = points[peak];
    double total = 1;
    double w = 1;
    for (int i = peak; i > 0; --i) {
        w *= (i * (1 - t)) / ((n - i + 1) * t);
        sum += points[i - 1] * w;
        total += w;
    }
    w = 1;
    for (int i = peak; i < n; ++i) {
        w *= ((n - i) * t) / ((i + 1) * (1 - t));
        sum += points[i + 1] * w;
        total += w;
    }
    return sum * (1 / total);
}

void BezierCurve::interpolateLevel(Points& row, double t) {
    for (std::size_t i = 1; i < row.size(); ++i)
        row[i - 1] = Point2D::lerp(row[i - 1], row[i], t);
    row.pop_back();
}

Point2D BezierCurve::improvementTask(const Points& points, double t) {
    if (points.empty())
        throw std::invalid_argument("Missing control points");
    Points row = points;
    while (row.size() > 1)
        interpolateLevel(row, t);
    return row.front();
}

Point2D BezierCurve::evaluate(double t, Method method) const {
    return method == Method::Bernstein ? basicTask(controls, t)
                                       : improvementTask(controls, t);
}

StrokeBuffer::StrokeBuffer(int width, int height)
    : width(width), height(height), coverage(width * height) {}

void StrokeBuffer::clear() {
    for (int i : touched)
        coverage[i] = 0;
    touched.clear();
}

void StrokeBuffer::addSegment(Point2D a, Point2D b) {
    // Pixel centers have integer coordinates, like SDL mouse positions.
    constexpr double radius = 2.0;
    constexpr double outer = radius + 0.5;
    const int left = std::max(0, int(std::ceil(std::min(a.x, b.x) - outer)));
    const int right = std::min(width - 1, int(std::floor(std::max(a.x, b.x) + outer)));
    const int top = std::max(0, int(std::ceil(std::min(a.y, b.y) - outer)));
    const int bottom = std::min(height - 1, int(std::floor(std::max(a.y, b.y) + outer)));
    const double dx = b.x - a.x, dy = b.y - a.y;
    const double length2 = dx * dx + dy * dy;

    for (int y = top; y <= bottom; ++y) {
        for (int x = left; x <= right; ++x) {
            const double dot = (x - a.x) * dx + (y - a.y) * dy;
            const double u = length2 == 0 ? 0 : std::max(0.0, std::min(1.0, dot / length2));
            const double ex = x - (a.x + u * dx), ey = y - (a.y + u * dy);
            const double weight = outer - std::sqrt(ex * ex + ey * ey);
            if (weight <= 0) continue;

            // The nearest segment determines coverage. Overlapping samples
            // must not brighten a pixel each time the curve is sampled.
            const int index = y * width + x;
            const auto value = std::uint8_t(std::lround(255 * std::min(1.0, weight)));
            if (value > coverage[index]) {
                if (!coverage[index]) touched.push_back(index);
                coverage[index] = value;
            }
        }
    }
}

std::uint8_t StrokeBuffer::alpha(int index, bool antialias) const {
    if (antialias) return coverage[index];
    return coverage[index] >= 128 ? 255 : 0;
}
