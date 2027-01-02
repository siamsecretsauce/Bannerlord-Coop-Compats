"""Adds what the archives don't hold, for the server test: the mods' project.mbproj files and a small Native.
The project files are stand-ins: the ids are the ones the game's own code asks for, the file names are the real files of the mods."""
import os, re, sys
root = sys.argv[1]
def project(module, files):
    folder = os.path.join(root, module, 'ModuleData'); os.makedirs(folder, exist_ok=True)
    lines = ''.join('\t<file id="%s" name="ModuleData/%s" type="%s"/>\n' % (i, n, i[5:]) for i, n in files)
    open(os.path.join(folder, 'project.mbproj'), 'w').write('<base type="solution">\n%s</base>\n' % lines)
project('ArtemsCinematicCombat', [('soln_action_sets', 'action_sets.xml'), ('soln_action_types', 'action_types.xml')])
project('CleaveDismemberment', [('soln_action_sets', 'cleave_action_sets.xml'), ('soln_action_types', 'cleave_action_types.xml')])
project('CombatAnimationOverhaul', [('soln_action_sets', 'rst_action_sets.xml'), ('soln_action_types', 'rst_action_types.xml')])
project('RealisticCombatAdjustments', [('soln_combat_parameters', 'realistic_combat_parameters.xml'), ('soln_native_parameters', 'realistic_native_parameters.xml')])
project('Native', [('soln_action_sets', 'action_sets.xml'), ('soln_action_types', 'action_types.xml')])
read = lambda m, n: open(os.path.join(root, m, 'ModuleData', n), encoding='utf-8-sig').read()
# Native: every vanilla action that the mods' files mention, each with an animation of its own.
types = set(re.findall(r"@type='(act_[^']+)'", read('CombatAnimationOverhaul', 'rst_action_sets.xslt'))) | {t for t in re.findall(r'type="(act_[^"]+)"', read('CleaveDismemberment', 'cleave_action_sets.xml')) if 'cleave' not in t}
own = set(re.findall(r'name="(act_[^"]+)"', read('ArtemsCinematicCombat', 'action_types.xml') + read('CombatAnimationOverhaul', 'rst_action_types.xml') + read('CleaveDismemberment', 'cleave_action_types.xml')))
types = sorted(types - own)
vanilla = set(re.findall(r'animation="([^"]+)"', read('CleaveDismemberment', 'cleave_action_sets.xml')))
vanilla = sorted(a for a in vanilla if not a.startswith('cleave_'))
sets = ''.join('<action type="%s" animation="vanilla_%s"/>' % (t, t) for t in types)
open(os.path.join(root, 'Native/ModuleData/action_sets.xml'), 'w').write('<action_sets><action_set id="as_human_warrior" skeleton="human_skeleton" movement_system="bipedal">%s</action_set></action_sets>' % sets)
open(os.path.join(root, 'Native/ModuleData/action_types.xml'), 'w').write('<action_types>%s</action_types>' % ''.join('<action name="%s"/>' % t for t in types))
print('Native stand-in: %d actions; animations Cleave names that do not start with cleave_: %d %s' % (len(types), len(vanilla), vanilla[:4]))
