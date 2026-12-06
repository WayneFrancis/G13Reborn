package io.github.waynefrancis.g13companion.locator;

/** Homogeneous segment clipping before perspective divide. The six clip
 * planes prevent near-plane crossings and off-screen edges from producing
 * unbounded GUI coordinates. No Minecraft dependencies.
 */
public final class LocatorProjection {
    private LocatorProjection() {}
    public record Point(double x, double y, double z, double w) {
        Point lerp(Point b, double t) {
            return new Point(x+(b.x-x)*t, y+(b.y-y)*t, z+(b.z-z)*t, w+(b.w-w)*t);
        }
        boolean finite() {
            return Double.isFinite(x) && Double.isFinite(y) && Double.isFinite(z) && Double.isFinite(w);
        }
        double plane(int i) {
            return switch (i) {
                case 0 -> w+x;
                case 1 -> w-x;
                case 2 -> w+y;
                case 3 -> w-y;
                case 4 -> w+z;
                case 5 -> w-z;
                default -> w-0.00001;
            };
        }
    }
    public record Segment(double x1, double y1, double x2, double y2) {}
    public static Segment clip(Point a, Point b, int width, int height) {
        if (width <= 0 || height <= 0 || !a.finite() || !b.finite()) return null;
        double lo=0, hi=1;
        for (int i=0; i<7; i++) {
            double da=a.plane(i), db=b.plane(i);
            if (da<0 && db<0) return null;
            if (da<0 || db<0) {
                double t=da/(da-db);
                if (da<0) lo=Math.max(lo,t); else hi=Math.min(hi,t);
                if (lo>hi) return null;
            }
        }
        Point p=a.lerp(b,lo), q=a.lerp(b,hi);
        if (p.w<=0 || q.w<=0) return null;
        return new Segment(pixel(p.x/p.w,width),pixel(-p.y/p.w,height),
            pixel(q.x/q.w,width),pixel(-q.y/q.w,height));
    }
    private static double pixel(double ndc, int size) {
        return Math.max(0,Math.min(size,(ndc+1)*size*.5));
    }
}
