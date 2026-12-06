package io.github.waynefrancis.g13companion.locator;

import com.mojang.math.Axis;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;
import org.joml.Matrix4f;
import org.joml.Vector4f;

/** Draw projected world edges on the ordinary GUI layer, not a world
 * framebuffer. Never changes world depth state or camera matrices.
 */
final class LocatorHudWireframe {
    private final Matrix4f viewProjection;
    private final Vec3 camera;

    LocatorHudWireframe(Matrix4f modelView, Matrix4f projection, Vec3 camera) {
        this.viewProjection = new Matrix4f(projection).mul(modelView);
        this.camera = camera;
    }

    void box(GuiGraphics graphics, AABB box, int color) {
        LocatorProjection.Point[] corners = new LocatorProjection.Point[8];
        for (int i=0; i<8; i++) {
            float x=(float)(((i&1)==0?box.minX:box.maxX)-camera.x);
            float y=(float)(((i&2)==0?box.minY:box.maxY)-camera.y);
            float z=(float)(((i&4)==0?box.minZ:box.maxZ)-camera.z);
            var p=viewProjection.transform(new Vector4f(x,y,z,1));
            corners[i]=new LocatorProjection.Point(p.x,p.y,p.z,p.w);
        }
        for (int i=0; i<8; i++) {
            for (int bit=1; bit<=4; bit<<=1) {
                if ((i&bit)!=0) continue;
                var edge=LocatorProjection.clip(corners[i],corners[i|bit],graphics.guiWidth(),graphics.guiHeight());
                if (edge!=null) line(graphics,edge,color);
            }
        }
    }

    private static void line(GuiGraphics graphics, LocatorProjection.Segment s, int color) {
        double dx=s.x2()-s.x1(), dy=s.y2()-s.y1();
        int length=(int)Math.ceil(Math.hypot(dx,dy));
        if (length==0) return;
        var pose=graphics.pose();
        pose.pushPose();
        try {
            pose.translate(s.x1(),s.y1(),0);
            pose.mulPose(Axis.ZP.rotation((float)Math.atan2(dy,dx)));
            graphics.fill(0,-1,length,1,color);
        } finally { pose.popPose(); }
    }
}
