// Short written tips, one per kind of mistake.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public class Lesson
    {
        public string FindingId;
        public string Title;
        public string What;
        public string Why;
        public string Fix;
    }

    public static class Lessons
    {
        static readonly IList<Lesson> all = Array.AsReadOnly(new Lesson[]
        {
            Make("overshoot", "Flying past the target",
                "Your first movement ends behind the target, so you have to come back.",
                "Usually you brake too late, or your sensitivity is higher than your hand can control. Gripping the mouse hard makes it worse.",
                "Look at the target, not at the crosshair. Start fast, then let the last third of the movement glide. If it happens on nearly every flick, run the sensitivity finder."),
            Make("undershoot", "Stopping short",
                "Your first movement ends before the target and you need a second push.",
                "Often it is caution: you slow down early because you are afraid of going past. A low sensitivity with only the wrist does the same.",
                "Aim for the far half of the target for a few runs. On long ways, move from the elbow and keep the wrist for the last bit."),
            Make("off_axis", "Missing to the side",
                "The distance is right, but you land next to the target.",
                "The hand moves in an arc around the wrist or elbow, so a straight line needs both to work together. A mouse held at an angle tilts every movement.",
                "Check that moving the mouse straight sideways moves the view straight sideways. Then practise diagonal and vertical flicks slowly until the line is straight."),
            Make("slow_reaction", "Slow to start",
                "The target is there, but your hand waits before it moves.",
                "You may be looking for the target with your crosshair instead of your eyes, or you are tired. Tense hands also start later.",
                "Keep your eyes on the middle of the screen and relaxed. Do short reflex rounds and stop when you get slower, not when you are exhausted."),
            Make("hesitation", "Waiting before the click",
                "You are on the target already, but the shot comes late.",
                "You check twice whether you are really on it. That is a habit from missing, not a lack of aim.",
                "Play a few rounds where speed counts more than hits, with large targets. Click as soon as you arrive, then bring the size down again."),
            Make("many_corrections", "Too many small corrections",
                "After the first movement you still need several little ones.",
                "Each correction is itself a bit off, mostly because it is rushed or the hand is tense.",
                "Do one calm correction instead of three quick ones. Small, close targets at a slow pace train exactly this."),
            Make("curved_path", "Taking the long way",
                "Your aim travels clearly further than the straight line.",
                "You start moving before you know where to go, then bend the path on the way.",
                "Find the target with your eyes first, then move. Half a tenth of a second of looking saves more than it costs."),
            Make("low_accuracy", "Too many misses",
                "Many of your shots are fired while you are not on the target.",
                "You click in a rhythm instead of when you arrive, or you fire during the movement.",
                "Play one run in which every shot has to hit, no matter how slow. Speed comes back by itself, clean clicks do not."),
            Make("vanished", "Too slow for the target",
                "Targets are gone before you get your shot off.",
                "Time is lost before the movement, in corrections, or before the click. The other findings of the run show which one.",
                "Train the same movement with a larger target first, and make it smaller once you hit nearly all of them."),
            Make("early_click", "Clicking too early",
                "Your misses land in front of the moving target.",
                "You wait ahead of it and lose patience at the last moment.",
                "Hold still, watch the edge of the target and click when it touches the middle of the crosshair. Or move along with it, then the moment lasts longer."),
            Make("late_click", "Clicking too late",
                "Your misses land behind the moving target.",
                "You react when you see it on the crosshair, and by the time your finger moves it is gone.",
                "Match the target's speed for a moment before you shoot. If you prefer to wait, wait a little further ahead."),
            Make("low_tracking", "Losing the target",
                "You are off the moving target for much of the time.",
                "Mostly the hand moves in small jumps after the target instead of moving with it.",
                "Pick a slower and larger target and look for one smooth movement. Make it harder only when you stay on it most of the time."),
            Make("tracking_lag", "Following late",
                "Your aim does what the target did a moment ago.",
                "You correct the distance instead of copying the speed, so you are always one reaction behind.",
                "Once you are on the target, think about its speed and direction, not its position. Regular movements are ideal for learning it."),
            Make("tracking_ahead", "Running ahead",
                "Your aim sits in front of the moving target.",
                "You guess where it will go and push a bit too hard.",
                "Ease off until the target sits in the middle again. A calm hand beats a good guess, because targets turn."),
            Make("shaky_tracking", "Shaky hand",
                "Your aim trembles while you follow the target.",
                "A tight grip, tense shoulders or aiming only with the fingers. Coffee and cold hands do their part.",
                "Hold the mouse just firmly enough that it does not slip, drop your shoulders and let the forearm do the slow movements. Warm up first."),
            Make("slow_turns", "Late when the target turns",
                "When the target changes direction, you keep going the old way for too long.",
                "You expect it to carry on. The hand first has to stop before it can turn.",
                "Watch the target itself, not the gap to your crosshair. Keep your grip loose so that stopping costs no effort."),
            Make("false_start", "Clicking too soon",
                "You click before the target gives the signal.",
                "You guess the moment instead of waiting for it. That feels fast, but in a match it is a shot into the wall that gives you away.",
                "Look at the target without thinking about the click, and let the change itself move your finger. Every wait is random, so guessing cannot work."),
            Make("wrong_target", "Shooting the wrong ones",
                "You shoot targets that you should have left alone.",
                "Your finger is already on its way before you know what you see. Speed counts for nothing if the choice is wrong.",
                "Look at the shape first, then decide, then move. A tenth of a second later but right is worth more. The speed comes back with practice."),
            Make("peek_missed", "First shot beside the enemy",
                "You shoot when somebody peeks, but the shot goes past and they get away.",
                "The finger is quicker than the hand: you click while the crosshair is still on its way. Every shot beside them costs more time than a short stop would.",
                "Stop on the body first, then click once. The body is large and always below the head, so it forgives a small mistake. Go for the head when most of your first shots land."),
            Make("peek_late", "Gone before your shot",
                "Enemies are back behind the wall before you shoot at all.",
                "You look at one edge while they come from the other, or you wait for a perfect view. A shoulder peek is over in less than a second.",
                "Look at the middle of the gap and let both edges sit in the corner of your eye. Move as soon as anything shows, you can still correct on the way."),
            Make("one_side", "One side is slower",
                "Enemies from one side take you clearly longer to hit than from the other.",
                "Pushing the mouse outwards and pulling it inwards use different muscles, and most people also watch one edge more closely.",
                "Put your crosshair exactly in the middle between the edges. Then practise short flicks towards your slow side, calmly, until both feel the same."),
            Make("flash_late", "Turned away too late",
                "The flash goes off while you still see it, and the enemy comes while you are blind.",
                "You wait to see where the orb flies, or you finish what you were doing first. A quick flash leaves you only about half a second.",
                "Decide before it happens: whatever flies in, turn at once, to the side it does not come from. Moving the mouse a lot matters more than moving it precisely."),
            Make("flash_far", "Turned too far",
                "You look much further away than you need to, and the way back takes too long.",
                "Turning all the way round feels safer. But a flash beside or behind you does nothing, and every extra degree has to be moved twice.",
                "Turn about a quarter circle, until the orb is out of the picture. Use the same movement every time, then your hand knows the way back."),
            Make("flash_back", "Slow way back",
                "You dodge the flash, but look at the gap again too late.",
                "You wait until you are sure that it is over, or you search for the place where you were looking before.",
                "The flash is over the moment it goes off. Start back then, in one movement of the same length, and end at head height."),
            Make("flash_head", "Missed the head after the flash",
                "You are back in time, but the shot goes into the body or past the enemy.",
                "After a big turn the hand is still moving when the finger clicks, and the crosshair often ends too low.",
                "Finish the turn, stop for a moment, then make the last small movement to the head. Half a tenth of a second for stopping is cheaper than a second shot."),
            Make("uneven_reaction", "Up and down reaction",
                "Some tries are quick, others are much slower.",
                "Attention comes and goes. Tiredness, noise around you, or staring too hard at one point make the slow tries.",
                "Do short sets of ten and rest your eyes in between. Your median tells you more than your best try. All times include the delay of your monitor and mouse, so compare only runs from the same PC."),
            Make("crosshair_height", "Crosshair not at head height",
                "When somebody appears, you first have to move up or down to reach the head.",
                "The eye drops to the floor or drifts up while you wait or walk. Every degree up or down costs time before you can shoot.",
                "On level ground heads are on the horizon, at any distance. Put your crosshair there, just beside the edge, and keep it there while you wait. Then a peek needs only a small move to the side, or none.")
        });

        static Lesson Make(string id, string title, string what, string why, string fix)
        {
            Lesson l = new Lesson();
            l.FindingId = id; l.Title = title; l.What = what; l.Why = why; l.Fix = fix;
            return l;
        }

        public static IList<Lesson> All { get { return all; } }

        /// <summary>Null for strengths and unknown ids.</summary>
        public static Lesson Get(string findingId)
        {
            foreach (Lesson l in all) if (l.FindingId == findingId) return l;
            return null;
        }
    }
}
