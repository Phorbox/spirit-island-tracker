-- Reference data: expansions, spirits, adversaries, scenarios.
-- INSERT IGNORE keeps this re-runnable. Add new content here as it is released.

SET NAMES utf8mb4;

INSERT IGNORE INTO expansions (name, sort_order) VALUES
    ('Base Game', 1), ('Branch & Claw', 2), ('Promo Pack 1', 3), ('Jagged Earth', 4),
    ('Promo Pack 2', 5), ('Horizons of Spirit Island', 6), ('Nature Incarnate', 7);

INSERT IGNORE INTO spirits (name, expansion_id)
SELECT s.name, e.id FROM (
    SELECT 'Lightning''s Swift Strike' AS name, 'Base Game' AS exp UNION ALL
    SELECT 'River Surges in Sunlight', 'Base Game' UNION ALL
    SELECT 'Vital Strength of the Earth', 'Base Game' UNION ALL
    SELECT 'Shadows Flicker Like Flame', 'Base Game' UNION ALL
    SELECT 'Thunderspeaker', 'Base Game' UNION ALL
    SELECT 'A Spread of Rampant Green', 'Base Game' UNION ALL
    SELECT 'Ocean''s Hungry Grasp', 'Base Game' UNION ALL
    SELECT 'Bringer of Dreams and Nightmares', 'Base Game' UNION ALL
    SELECT 'Keeper of the Forbidden Wilds', 'Branch & Claw' UNION ALL
    SELECT 'Sharp Fangs Behind the Leaves', 'Branch & Claw' UNION ALL
    SELECT 'Heart of the Wildfire', 'Promo Pack 1' UNION ALL
    SELECT 'Serpent Slumbering Beneath the Island', 'Promo Pack 1' UNION ALL
    SELECT 'Stone''s Unyielding Defiance', 'Jagged Earth' UNION ALL
    SELECT 'Shroud of Silent Mist', 'Jagged Earth' UNION ALL
    SELECT 'Vengeance as a Burning Plague', 'Jagged Earth' UNION ALL
    SELECT 'Lure of the Deep Wilderness', 'Jagged Earth' UNION ALL
    SELECT 'Many Minds Move as One', 'Jagged Earth' UNION ALL
    SELECT 'Volcano Looming High', 'Jagged Earth' UNION ALL
    SELECT 'Fractured Days Split the Sky', 'Jagged Earth' UNION ALL
    SELECT 'Starlight Seeks Its Form', 'Jagged Earth' UNION ALL
    SELECT 'Grinning Trickster Stirs Up Trouble', 'Jagged Earth' UNION ALL
    SELECT 'Shifting Memory of Ages', 'Jagged Earth' UNION ALL
    SELECT 'Downpour Drenches the World', 'Promo Pack 2' UNION ALL
    SELECT 'Finder of Paths Unseen', 'Promo Pack 2' UNION ALL
    SELECT 'Devouring Teeth Lurk Underfoot', 'Horizons of Spirit Island' UNION ALL
    SELECT 'Eyes Watch From the Trees', 'Horizons of Spirit Island' UNION ALL
    SELECT 'Fathomless Mud of the Swamp', 'Horizons of Spirit Island' UNION ALL
    SELECT 'Rising Heat of Stone and Sand', 'Horizons of Spirit Island' UNION ALL
    SELECT 'Sun-Bright Whirlwind', 'Horizons of Spirit Island' UNION ALL
    SELECT 'Ember-Eyed Behemoth', 'Nature Incarnate' UNION ALL
    SELECT 'Hearth-Vigil', 'Nature Incarnate' UNION ALL
    SELECT 'Towering Roots of the Jungle', 'Nature Incarnate' UNION ALL
    SELECT 'Breath of Darkness Down Your Spine', 'Nature Incarnate' UNION ALL
    SELECT 'Relentless Gaze of the Sun', 'Nature Incarnate' UNION ALL
    SELECT 'Wandering Voice Keens Delirium', 'Nature Incarnate' UNION ALL
    SELECT 'Wounded Waters Bleeding', 'Nature Incarnate' UNION ALL
    SELECT 'Dances Up Earthquakes', 'Nature Incarnate'
) s JOIN expansions e ON e.name = s.exp;

INSERT IGNORE INTO adversaries (name, expansion_id)
SELECT a.name, e.id FROM (
    SELECT 'Brandenburg-Prussia' AS name, 'Base Game' AS exp UNION ALL
    SELECT 'England', 'Base Game' UNION ALL
    SELECT 'Sweden', 'Base Game' UNION ALL
    SELECT 'France (Plantation Colony)', 'Branch & Claw' UNION ALL
    SELECT 'Habsburg Monarchy (Livestock Colony)', 'Jagged Earth' UNION ALL
    SELECT 'Russia', 'Jagged Earth' UNION ALL
    SELECT 'Scotland', 'Promo Pack 2' UNION ALL
    SELECT 'Habsburg Mining Expedition', 'Nature Incarnate'
) a JOIN expansions e ON e.name = a.exp;

INSERT IGNORE INTO scenarios (name, expansion_id)
SELECT s.name, e.id FROM (
    SELECT 'Blitz' AS name, 'Base Game' AS exp UNION ALL
    SELECT 'Guard the Isle''s Heart', 'Base Game' UNION ALL
    SELECT 'Rituals of Terror', 'Base Game' UNION ALL
    SELECT 'Dahan Insurrection', 'Base Game' UNION ALL
    SELECT 'Second Wave', 'Branch & Claw' UNION ALL
    SELECT 'Powers Long Forgotten', 'Branch & Claw' UNION ALL
    SELECT 'Ward the Shores', 'Branch & Claw' UNION ALL
    SELECT 'Rituals of the Destroying Flame', 'Branch & Claw' UNION ALL
    SELECT 'Elemental Invocation', 'Jagged Earth' UNION ALL
    SELECT 'Despicable Theft', 'Jagged Earth' UNION ALL
    SELECT 'The Great River', 'Jagged Earth' UNION ALL
    SELECT 'A Diversity of Spirits', 'Promo Pack 2' UNION ALL
    SELECT 'Varied Terrains', 'Promo Pack 2' UNION ALL
    SELECT 'Surges of Colonization', 'Nature Incarnate' UNION ALL
    SELECT 'Destiny Unfolds', 'Nature Incarnate'
) s JOIN expansions e ON e.name = s.exp;
