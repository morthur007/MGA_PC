from report import *
colors=dict(A="#5e6b85",B="#ad4a05",C="#007566")
def fmt(x):
 if isinstance(x,(float,int)):return f"{x:,.2f}".translate(str.maketrans(".,",",."))
 return "—"
def plot(case,pos):
 xy={k:[(max(1,t),v[pos]) for t,v in curves.get((case,k),[]) if len(v)>pos and t<=300] for k in colors}
 data=[v for c in xy.values() for t,v in c]
 if not data:return ""
 lo=math.floor(min(data)/50)*50-20
 hi=max(data)+50
 def X(t):return 65+math.log(t)/math.log(300)*825
 def Y(v):return 230-(v-lo)/(hi-lo)*193
 svg=['<svg xmlns="http://www.w3.org/2000/svg" role="img" viewBox="0 0 930 270"><title>'+case+f' · {pos+1}ª posição em m/s</title>']
 for i in range(5):
  v=lo+(hi-lo)*i/4;y=Y(v)
  svg.append(f'<path d="M65 {y}H890" stroke="#d9e1e8"/><text x="55" y="{y+4}" text-anchor="end">{v:.0f}</text>')
 for t in times:
  x=X(t)
  svg.append(f'<path d="M{x} 37V230" stroke="#e6ebe9"/><text x="{x}" y="251" text-anchor="middle">{t}s</text>')
 for k,c in xy.items():
  if not c:continue
  c=[v for i,v in enumerate(c) if i==len(c)-1 or c[i+1][0]>1]
  line="M"+" ".join(map(str,(X(c[0][0]),Y(c[0][1]))))+"".join(f"H{X(t)}V{Y(v)}" for t,v in c[1:])+f"H{X(300)}"
  svg.append(f'<path d="{line}" stroke="{colors[k]}" stroke-width="2.6" fill="none" stroke-dasharray="{dict(A="6 5",B="3 3",C="none")[k]}"/>')
  for t,v in c:svg.append(f'<circle cx="{X(t)}" cy="{Y(v)}" r="3.5" fill="{colors[k]}"><title>{k} · {fmt(t)} s · {fmt(v)} m/s</title></circle>')
 return "".join(svg)+"</svg>"
body="""<!doctype html><html lang="pt-BR"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>MGA_PC · Convergência</title>
<style>body{font:16px system-ui;margin:35px auto;background:#f3f6f8;color:#192b37;max-width:1000px;padding:0 15px}section{background:white;padding:24px 30px;margin:18px 0;border:1px solid #d5dfe3;border-radius:9px}h1{font-size:32px;margin-bottom:6px}h2{margin:0}h3{margin-bottom:0}small{color:#526875}text{font:13px system-ui;fill:#354b62}table{border-collapse:collapse;font-variant-numeric:tabular-nums;width:100%;font-size:14px}td,th{text-align:right;padding:7px;border-bottom:1px solid #ddd}td:first-child,th:first-child{text-align:left}summary{cursor:pointer;padding:12px 0}svg{width:100%;display:block}.table{overflow:auto}b{padding-right:16px}</style>
<h1>MGA_PC · Convergência em quatro flybys</h1>
<p>Mono · 6 trabalhadores por busca · DSM e múltiplas sementes ligados · 300 segundos de observação</p>
<p><b style="color:#5e6b85">A　B1 sequencial</b><b style="color:#ad4a05">B　Líderes</b><b style="color:#007566">C　Intercalada + refino</b></p>
<p>Tempo em escala logarítmica. Menor Δv é melhor. As linhas coincidem quando as soluções têm o mesmo custo. Passe o ponteiro sobre os pontos e os valores para detalhes. As buscas foram interrompidas pelo medidor. Não há previsão do ótimo final.</p>"""
for case in ["Jool","Neidon"]:
 body+=f"<section><h2>{case}</h2>"
 for pos in range(5):
  body+=f'<details {"open" if pos==0 else ""}><summary>{pos+1}ª posição · Δv total (m/s)</summary>'+plot(case,pos)+'</details>'
 body+='<h3>Ranking publicado por instante</h3><p><small>Δv em m/s. Cobertura inclui as 60 sequências iniciais. CPU em segundos acumulados. Δ RAM é a diferença da memória gerenciada em MiB desde a primeira amostra.</small></p><div class="table"><table><tr>'+''.join('<th>'+x+'</th>' for x in ['t','Modo','1ª','2ª','3ª','4ª','5ª','Cobertura','CPU','Δ RAM'])+'</tr>'
 for t in times:
  for r in rows:
   if r["case"]!=case or r["seconds"]!=t:continue
   k=r["mode"]
   body+=f'<tr><td>{t}s</td><td style="color:{colors[k]}">{k}</td>'
   for j in range(1,6):body+=f"""<td title="{html.escape(r[f'route{j}'])} · {r[f'version{j}']}">{fmt(r[f'dv{j}'])}</td>"""
   body+=f"""<td>{r['coverage']}</td><td>{fmt(r['cpu_s'])}</td><td>{fmt(r['managed_delta_MiB'])}</td></tr>"""
 body+='</table></div><h3>Tempo de trabalho concluído após A</h3><p><small>Soma das durações individuais dos trabalhos concluídos, incluindo esperas internas. O tempo de itens ainda em andamento fica fora dessa conta.</small></p>'
 for r in rows:
  if r["case"]!=case or r["seconds"]!=300:continue
  body+='<p>'+r['mode']+'</p><div style="display:flex;color:white">'
  for letter,color in zip("BCDE",["#476282","#1b8070","#905737","#715594"]):
   v=r['work_'+letter]*100
   if v>0:body+=f'<div style="background:{color};width:{v}%;padding:8px 0;text-align:center;font-size:12px">{letter} {v:.1f}%</div>'
  body+='</div>'
 body+='</section>'
(out/'convergencia.html').write_text(body+"</html>",encoding="utf8")
