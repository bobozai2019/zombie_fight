"""离线输出《暗黑地牢 1》公式与逐招推导。运行 python tool/dd1-skill-derivation.py [--test]。
只读加载简报。通过 AST 记录实际执行的赋值、附效和函数返回值，核对后独立封装。"""
from pathlib import Path
import ast
import base64
import copy
import gzip
import hashlib
import json
import runpy
import sys
import numpy as np

HERE = Path(__file__).resolve().parent
audit = runpy.run_path(str(HERE / "dd1-skill-audit.py"))
b, r, v = audit["b"], audit["r"], audit["v"]
meta, ids = r["meta"], r["ids"]
enemies, cases = r["pool"][5], r["cases"]
target = b["target"].with_name("暗黑地牢1技能公式与逐招推导.html")
formulas, slots, log = [], [], []


def capture(fid, pos, value):
    slots[fid][pos] = value
    return value


def record(fid, value, key=None):
    entry = [fid, value, *slots[fid]]
    if key is not None:
        entry.append(ids[key])
    log.append(entry)
    return value


def call(name, *args):
    return ast.Call(ast.Name(name, ast.Load()), list(args), [])


class Operands(ast.NodeTransformer):
    """把有效的操作数读数嵌入原表达式，不重复求值，保留短路顺序。"""
    def __init__(self, fid):
        self.fid = fid
        self.values = []

    def visit(self, node):
        if isinstance(node, ast.Constant):
            return node
        if isinstance(node, ast.BinOp):
            node.left = self.visit(node.left)
            node.right = self.visit(node.right)
        elif isinstance(node, ast.UnaryOp) and isinstance(node.op, ast.USub):
            node.operand = self.visit(node.operand)
        elif isinstance(node, ast.Call) and ast.unparse(node.func) in {
                "max", "min", "clamp", "abs", "math.floor", "math.ceil", "int"} and not node.keywords:
            node.args = [self.visit(x) for x in node.args]
        elif isinstance(node, ast.Tuple):
            node.elts = [self.visit(x) for x in node.elts]
        else:
            # 条件、查表、聚合器、递归和嵌套调用只替换实际返回的结果。
            self.values.append(node)
            return ast.Name("VAL_" + str(len(self.values)-1), ast.Load())
        return node


class Wrap(ast.NodeTransformer):
    def __init__(self, fid, values):
        self.fid, self.values = fid, values

    def visit_Name(self, node):
        if not node.id.startswith("VAL_"):
            return node
        i = int(node.id[4:])
        return call("_capture", ast.Constant(self.fid), ast.Constant(i), self.values[i])


class Trace(ast.NodeTransformer):
    def __init__(self):
        self.scope = "calc"

    def visit_FunctionDef(self, node):
        old, self.scope = self.scope, node.name
        self.generic_visit(node)
        self.scope = old
        return node

    def expr(self, stmt, lhs, expr, key=None):
        fid = len(formulas)
        if isinstance(expr, ast.IfExp):
            return ast.IfExp(expr.test,self.expr(stmt,lhs,expr.body,key),self.expr(stmt,lhs,expr.orelse,key))
        source = ast.unparse(expr)
        rewrite = Operands(fid)
        body = rewrite.visit(copy.deepcopy(expr))
        formulas.append([stmt.lineno, self.scope, lhs, source, ast.unparse(body),
                         [ast.unparse(x) for x in rewrite.values]])
        slots.append([None]*len(rewrite.values))
        return call("_record", ast.Constant(fid), Wrap(fid, rewrite.values).visit(body),
                    key if key is not None else ast.Constant(None))

    def visit_Assign(self, node):
        if node.lineno < 128 or node.lineno in (141, 205, 264, 406):
            return node
        if node.lineno == 131 and ast.unparse(node.targets[0]) != 'eligible':
            return node
        lhs = " = ".join(ast.unparse(t) for t in node.targets)
        if lhs in ("pool0", "move", "shift", "afterform", "k", "access"):
            return node
        node.value = self.expr(node, lhs, node.value)
        return node

    def visit_AugAssign(self, node):
        if not isinstance(node.target, ast.Name):
            return node
        lhs = node.target.id
        expr = ast.BinOp(ast.Name(lhs, ast.Load()), node.op, node.value)
        return ast.copy_location(ast.Assign([node.target], self.expr(node,lhs,expr)),node)

    def visit_Return(self, node):
        if self.scope != "calc" and node.value is not None:
            node.value = self.expr(node, self.scope+"()", node.value)
        return node

    def visit_Expr(self, node):
        obj = node.value
        if isinstance(obj, ast.Call) and ast.unparse(obj.func) == "add":
            obj.args[1] = self.expr(node, "add", obj.args[1], copy.deepcopy(obj.args[0]))
        return node


def traced_function():
    src = HERE / "dd1-skill-effects.py"
    tree = ast.parse(src.read_text(encoding="utf8"))
    node = next(n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name=="calc")
    assert (node.lineno, node.end_lineno) == (120,431), "效果计算源码变动，请复核记录行号"
    tree.body = [Trace().visit(node)]
    env = dict(v["calc"].__globals__, _capture=capture, _record=record)
    exec(compile(ast.fix_missing_locations(tree), str(src), "exec"),env)
    return env["calc"]


def dump(x):
    return json.dumps(x, ensure_ascii=False, allow_nan=False, separators=(",",":"),
                      default=lambda q:q.tolist())


def pack(data):
    return base64.b64encode(gzip.compress(dump(data).encode(),compresslevel=3,mtime=0)).decode()


def sample(calc, ix, sheet, j):
    raw, weights, traces = [], [], []
    for e in enemies:
        log.clear()
        values, q = calc(ix+1,5,cases[j],e,skill=sheet[ix])
        if q:
            check = [0.]*len(meta)
            for t in log:
                if formulas[t[0]][2] == "add":
                    check[t[-1]] += t[1]
            assert check == values
        raw.append(values)
        weights.append(q)
        traces.append(log.copy() if q else [])
    a, w = np.asarray(raw),np.array(weights)
    avg = np.average(a,axis=0,weights=w) if sum(weights)>0 else np.zeros(len(meta))
    return avg, w.mean(), [w, {int(k):a[:,k] for k in np.nonzero(a.any(axis=0))[0]}, traces]

def data():
    scores, qty, unit, actions = b["calculate"]()
    assert b["render"](scores,qty,unit,actions) == b["target"].read_text(encoding="utf-8")
    old_scores, old_qty, old_unit, old_actions = b["legacy"]()
    calc = traced_function()
    P = r["price"](5)
    links = {"dark":"torch","pressure":"stress","selfbleed":"heal","stressres":"stress",
             "rip":"hit","blight":"bleed"}
    for family in r["fit7"].__defaults__[1]:
        first,*rest=family.split()
        links.update(dict.fromkeys(rest,first))
    locked = sorted(v["locked"] | {"weak","burden","lostheal","lostreceive","incoming","retaliation"})
    # 合并同组列，核对每个自由倍率的坐标更新式。
    design = r["merge"](old_qty[-1])*P / 100
    scale = old_unit / P
    for child,parent in links.items():
        design[:,ids[parent]] += design[:,ids[child]]
        design[:,ids[child]] = 0
        assert abs(scale[ids[parent]]-scale[ids[child]])<1e-12
    assert np.allclose(design@scale,old_scores[-1]/100)
    g = design.T@design+np.eye(len(P))
    y = design.sum(axis=0)+1
    cross = (g-np.diag(np.diag(g)))@scale
    for k,m in enumerate(meta):
        if m[0] not in links and m[0] not in locked:
            assert abs(np.clip((y[k]-cross[k])/g[k,k],.65,1.65)-scale[k])<1e-8
    scale = unit / P
    locked.append("stun")
    audit_rows,files = audit["index"]()
    tables = []
    nlogs = 0
    for rank,sheet in enumerate(audit["skills"]):
        baseline,prob0 = v["build"](5,skill_rows=sheet)
        raw, q = np.zeros_like(baseline),np.zeros_like(prob0)
        packed = []
        for i in range(len(sheet)):
            scenes = []
            for j in range(4):
                raw[i,j],q[i,j],samples = sample(calc,i,sheet,j)
                nlogs += sum(map(len,samples[2]))
                scenes.append(samples)
            packed.append(pack(scenes))
        np.testing.assert_allclose(raw,baseline,atol=1e-10,rtol=0)
        np.testing.assert_allclose(q,prob0,atol=1e-12,rtol=0)
        mid = v["effective"](raw,5)
        tuned = v["retune"]({"l":5,"V":q,"X":mid},skill_rows=sheet)
        x5 = r["r5"](tuned,5,skill_rows=sheet)
        x6 = r["r6"](x5,5,skill_rows=sheet)
        b["apply_control"](x6,rank+1)
        expected = r["meanby"](x6,q)
        np.testing.assert_allclose(expected,qty[rank],atol=1e-9,rtol=0)
        np.testing.assert_allclose(((x6@unit)*q)@r["CW"]/(q@r["CW"]),actions[rank],atol=1e-8,rtol=0)
        rows=[]
        for i, (rec,a0,b0,attack,area,slots0,targs,cap) in enumerate(sheet):
            cube=np.stack([raw[i],mid[i],tuned[i],x5[i],x6[i]])
            detail=b["details_by_action"].get((rank+1,i+1))
            if detail:
                for k in [ids["stun"]]+([ids["move"]] if detail["move"] else []):
                    cube[:4,:,k]=0  # 编队值独立计入，阶段面板不使用旧值
            ks=np.nonzero(np.any(cube!=0,axis=(0,1)))[0]
            rows.append(dict(control=detail,rec=rec, a=a0,b=b0,gear=r["gear"][rec[0],5],q=q[i],
                             slots=slots0,targets=targs,area=area,cap=cap,
                             steps={int(k):cube[:,:,k] for k in ks},
                             mean=expected[i,ks],score=actions[rank,i],trace=packed[i]))
        tables.append(rows)
        print("记录",rank+1,sum(map(len,packed)),flush=True)
    enemy=[{k:e[k] for k in ("nm","size","race","stats","hidden")} for e in enemies]
    return dict(rows=tables,scores=scores,groups=r["rows"],names=r["order"],ctx=r["ctx"],
                formulas=formulas,meta=meta,P=P,unit=unit,scale=scale,diag=np.diag(g),y=y,
                cross=cross,locked=locked,links=links,enemy=enemy,cases=cases,threat=r["threats"](5),
                refs=audit_rows,files=files,nlogs=nlogs,
                gloss={k:desc for k,(_,desc) in audit["tests"].items()})


def main():
    obj = data()
    frame = (HERE / "dd1-skill-derivation.html").read_text(encoding="utf8")
    assert frame.count("@DATA@")==1
    out = frame.replace("@DATA@",dump(obj).replace("</","<\\/"))
    if "--test" in sys.argv:
        assert target.read_text(encoding="utf8")==out
    else:
        target.write_text(out,encoding="utf8",newline="\n")
    print("OK",target,len(out),hashlib.sha256(out.encode()).hexdigest()[:16])


if __name__ == "__main__":
    main()
