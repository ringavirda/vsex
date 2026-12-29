"""Vintage Story shape toolkit: geometry, lints, construction recipes."""
import os as _os

if _os.environ.get("VSSHAPE_GATE_DEPS"):
    import atexit as _atexit
    import sys as _sys

    def _write_gate_deps() -> None:
        """Write the .py files of the loaded vsshape modules, one path per line, to a pid-named file in the
        directory named by VSSHAPE_GATE_DEPS (set by `vsshape gate` for the command it runs)."""
        root = _os.path.dirname(_os.path.realpath(__file__)) + _os.sep
        paths = set()
        for module in list(_sys.modules.values()):
            file = getattr(module, "__file__", None)
            if file and file.endswith(".py"):
                real = _os.path.realpath(file)
                if real.startswith(root):
                    paths.add(real)
        with open(_os.path.join(_os.environ["VSSHAPE_GATE_DEPS"], str(_os.getpid())), "w") as f:
            f.write("\n".join(sorted(paths)))

    _atexit.register(_write_gate_deps)
