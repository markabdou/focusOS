import { useEffect, useState } from "react";
import { createRoot } from "react-dom/client";

type Step = { kind: "web" | "app" | "shortcut" | "package"; target: string };
type Mode = { id?: string; name: string; accent: string; actions: Step[] };
type Result = { target: string; status: string };
type Bridge = EventTarget & { postMessage(message: string): void };
declare global {
  interface Window { focusKey?: string; chrome?: { webview: Bridge } }
}

async function request<T>(path = "", method = "GET", data?: unknown): Promise<T> {
  const response = await fetch("/api" + (path==="/tasks"||path==="/apps"?path:"/modes"+path), {
    method,
    headers: { "Content-Type": "application/json", "X-Focus-Key": window.focusKey ?? "" },
    body: data ? JSON.stringify(data) : undefined,
  });
  if (!response.ok) {
    const problem = await response.json().catch(() => ({}));
    throw new Error(problem.error ?? "Request failed (" + response.status + ").");
  }
  return response.status === 204 ? undefined as T : response.json();
}

const colors = ["lime", "blue", "peach", "lilac"];
const examples = [
  {name:"Study", accent:"lime", site:"https://www.mtsu.edu/"},
  {name:"Gaming", accent:"lilac", site:"https://store.steampowered.com/"},
  {name:"Development", accent:"blue", site:"https://github.com/"},
];
function label(action:Step) {
  if(action.kind === "package") return action.target.split("|")[0];
  if(action.kind !== "web") return action.target.split("\\").pop()?.replace(/\.lnk$/i,"");
  try {return new URL(action.target).hostname.replace(/^www\./,"")} catch {return action.target}
}
type Todo={id:string;text:string;done:boolean};
type Choice=Step & {name:string; icon:string};
type Prefs={startup:boolean;widget:boolean;drag:boolean;preview:boolean;error?:string};
const send=(command:string)=>window.chrome?.webview.postMessage(command);
function SymbolMark({name}:{name:string}){
  const glyphs:Record<string,string>={
    Study:"M2 5 Q7 3 12 6 Q17 3 22 5 V20 Q17 18 12 21 Q7 18 2 20 Z M12 6 V21",
    Gaming:"M7 6 H17 Q20 6 21 11 L22 17 Q22 21 19 19 L15 15 H9 L5 19 Q2 21 2 17 L3 11 Q4 6 7 6 Z M6 11 H10 M8 9 V13 M16 12 h.3 M18 10 h.3",
    Development:"M7 6 L1 12 7 18 M17 6 L23 12 17 18 M14 3 L10 21",
    Power:"M12 2 V11 M6 5 A9 9 0 1 0 18 5",
    Reset:"M3 10 A9 9 0 1 1 5 18 M3 4 V10 H9",
    Mode:"M12 2 L23 8 12 14 1 8 Z M2 13 L12 19 22 13 M2 17 L12 23 22 17"
  };
  return <svg aria-hidden="true" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.65" strokeLinecap="round" strokeLinejoin="round"><path d={glyphs[name]??glyphs.Mode}/></svg>
}
function Dashboard() {
  const [prefs,setPrefs]=useState<Prefs>({startup:false,widget:false,drag:false,preview:false});
  const [tasks,setTasks]=useState<Todo[]>([]);
  const [draft,setDraft]=useState("");
  const [renaming,rename]=useState("");
  const [tab,setTab]=useState("Modes");
  const [apps,setApps]=useState<Choice[]>([]);
  const [scanning,scan]=useState(false);
  const [pick,setPick]=useState(false);
  const [query,search]=useState("");
  async function listApps(){
    setPick(true);search("");scan(true);
    try{setApps(await request<Choice[]>("/apps"))}catch{fail("Could not list applications. Try Browse instead.")}finally{scan(false)}
  }
  const hits=apps.filter(a=>a.icon && a.name.toLowerCase().includes(query.trim().toLowerCase())).slice(0,query.trim()?apps.length:9);
  function change(op:string,id?:string,done?:boolean){
    return perform(async()=>{
      setTasks(await request<Todo[]>("/tasks","POST",{op,id,done,text:draft}));
      if(op==="add"||op==="rename"||renaming===id&&op==="delete"){setDraft("");rename("")}
    });
  }
  const [modes,setModes]=useState<Mode[]>([]);
  const [editor,edit]=useState<Mode|null>(null);
  const [error,fail]=useState("");
  const [results,report]=useState<Result[]>([]);
  const [busy,lock]=useState(false);
  const [ready,loaded]=useState(false);
  const [removing,confirmRemove]=useState(false);
  function open(mode:Mode|null) {setPick(false);edit(mode);fail("");confirmRemove(false);}
  function reload(){ return request<Mode[]>().then(items=>{setModes(items);loaded(true)}); }
  useEffect(()=>{
    reload().catch(e=>fail(e.message));
    const bridge=window.chrome?.webview;
    function receive(e:Event) {
      const target=(e as MessageEvent).data;
      if(typeof target!=="string"){
        setPrefs(target);
        if(target.error)fail(target.error);
        request<Todo[]>("/tasks").then(setTasks).catch(e=>fail(e.message));
        return;
      }
      setPick(false);
      edit(last=>last && last.actions.length<15 ? {...last,actions:[...last.actions,{kind:"app",target}]} : last);
    }
    bridge?.addEventListener("message",receive);
    send("ready");
    return ()=>bridge?.removeEventListener("message",receive);
  },[]);
  async function perform(fn:()=>Promise<void>) {
    if(busy)return;
    lock(true);fail("");
    try {await fn()}catch(e){fail(e instanceof Error ? e.message : "Could not complete request.")}
    finally {lock(false)}
  }
  function save(mode:Mode) {
    return perform(async()=>{
      await request(mode.id ? "/"+mode.id : "",mode.id?"PUT":"POST", mode);
      await reload();open(null);
    })
  }
  function start(mode:Mode){
    report([]);
    return perform(async()=>report(await request<Result[]>("/"+mode.id+"/activate","POST")));
  }
  const message=error && <p className="error" role="alert">{error}</p>;
  return <main>
    <svg className="tide" viewBox="0 0 1200 800" preserveAspectRatio="none" aria-hidden="true">
      <defs>
        <linearGradient id="silk" x1="0" x2="1" y1="0" y2=".7">
          <stop stopColor="#b0cedf" stopOpacity=".08"/><stop offset=".42" stopColor="#b2c8e1" stopOpacity=".55"/>
          <stop offset=".65" stopColor="#cedef4" stopOpacity=".04"/><stop offset="1" stopColor="#c2bfda" stopOpacity=".6"/>
        </linearGradient>
      </defs>
      {Array.from({length:54},(_,i)=><path key={i} d={`M-10 ${480+i*6} C360 ${180+i*13} 760 ${1030-i*5} 1210 ${184+i*7}`} stroke="url(#silk)" strokeWidth={i===0?1.6:.8} fill="none"/>)}
    </svg>
    <header><strong><span className="brand" aria-hidden="true"/>FocusOS</strong>
      <nav>{["Modes","Checklist"].map(name=><button key={name} aria-pressed={name===tab} onClick={()=>setTab(name)}>{name}{name==="Checklist"?"  "+tasks.filter(t=>!t.done).length:""}</button>)}</nav>
      <button className="power" aria-label="Quit FocusOS" title="Quit FocusOS" onClick={()=>send("quit")}><SymbolMark name="Power"/></button></header>
    {prefs.preview && <p className="preview">Preview · Simulated launches</p>}
    <div className="workspace">
    {tab==="Checklist"?<section className="checklist">
      <div className="eyebrow">{tasks.filter(t=>t.done).length} / {tasks.length} COMPLETE</div>
      <h1>Checklist</h1>
      <form className="quick row" onSubmit={e=>{e.preventDefault();change(renaming?"rename":"add",renaming||undefined)}}>
        <input id="task" aria-label="Task" placeholder="What needs doing?" value={draft} maxLength={180} onChange={e=>setDraft(e.target.value)}/>
        {renaming&&<button type="button" onClick={()=>{rename("");setDraft("")}}>Cancel</button>}
        <button className="primary" disabled={!draft.trim()||busy}>{renaming?"Save":"+ Add task"}</button>
      </form>
      {message}
      {!tasks.length&&<p>Start with one task. It will appear in your desktop widget too.</p>}
      {tasks.map((t,i)=><div key={t.id} className="todo row">
        <input aria-label={"Complete "+t.text} type="checkbox" checked={t.done} onChange={()=>change("check",t.id,!t.done)} disabled={busy}/>
        <span className={t.done?"checked":""}>{t.text}</span>
        <button title="Move up" disabled={busy||i===0} onClick={()=>change("up",t.id)}>↑</button>
        <button title="Move down" disabled={busy||i===tasks.length-1} onClick={()=>change("down",t.id)}>↓</button>
        <button onClick={()=>{rename(t.id);setDraft(t.text);document.getElementById("task")?.focus()}}>Edit</button>
        <button className="danger" disabled={busy} onClick={()=>change("delete",t.id)}>Delete</button>
      </div>)}
    </section>:<>
    <section className="intro">
      <h1>Your modes</h1>
      <button disabled={busy||!ready} className="primary" onClick={()=>open({name:"",accent:"lime",actions:[]})}>＋ New mode</button>
    </section>
    {!editor && message}
    {!ready && !error && <p>Loading your workspace…</p>}
    {ready && modes.length===0 && <><h2 className="templates">Start with a template</h2>
      <div className="grid">{examples.map(x=><article key={x.name} className={x.accent}>
        <div className="emblem"><SymbolMark name={x.name}/></div><h3>{x.name}</h3>
        <p>{new URL(x.site).hostname}</p>
        <button onClick={()=>open({name:x.name,accent:x.accent,actions:[{kind:"web",target:x.site}]})}>Customize  →</button>
      </article>)}</div></>}
    <div className="grid">{modes.map(m=><article key={m.id} className={m.accent}>
      <div className="line"><div className="emblem"><SymbolMark name={m.name}/></div><small>{m.actions.length} {m.actions.length===1?"action":"actions"}</small></div>
      <h3>{m.name}</h3>
      <div className="pills">{m.actions.map(a=><span key={a.target} title={a.kind==="package"?label(a):a.target}>{label(a)}</span>)}</div>
      <div className="row"><button disabled={busy} className="launch" onClick={()=>start(m)}>▶ &nbsp; Launch</button>
      <button disabled={busy} onClick={()=>open(m)}>Edit</button></div>
    </article>)}</div>
    {results.length>0 && <section className="results" aria-live="polite"><h2>Last launch</h2>
      {results.map(x=><div className="line" key={x.target}><span>{x.target.includes("|") && !x.target.startsWith("https:") ? x.target.split("|")[0] : x.target}</span><b>{x.status}</b></div>)}</section>}
    </>}
    </div>
    <aside aria-label="Desktop preferences">
      <button id="widget" role="switch" aria-checked={prefs.widget} onClick={()=>send(prefs.widget?"widget-off":"widget-on")}>Desktop widget <i/></button>
      <button id="drag" role="switch" disabled={!prefs.widget} aria-checked={prefs.drag} title="Drag the widget by its logo" onClick={()=>send(prefs.drag?"drag-off":"drag-on")}>Drag widget <i/></button>
      <button id="reset" aria-label="Reset position" title="Reset position to top right" disabled={!prefs.widget} onClick={()=>send("reset-position")}><SymbolMark name="Reset"/></button>
      <button id="startup" role="switch" disabled={prefs.preview} aria-checked={prefs.startup} onClick={()=>send(prefs.startup?"startup-off":"startup-on")}>Start with Windows <i/></button>
    </aside>
    {editor && <div className="overlay">
      <form className={pick?"choosing":""} role="dialog" aria-modal="true" aria-label="Edit mode" onSubmit={e=>{e.preventDefault();if(!removing&&!pick)save(editor)}} onKeyDown={e=>{if(e.key==="Escape"&&!busy)pick?setPick(false):open(null)}}>
        <div className="line"><h2>{editor.id?"Edit mode":"Create a mode"}</h2>
          <button type="button" disabled={busy} aria-label="Close" onClick={()=>open(null)}>✕</button></div>
        <label>Mode name<input autoFocus required maxLength={48} placeholder="Evening study" value={editor.name}
          onChange={e=>edit({...editor,name:e.target.value})}/></label>
        <div className="row">{colors.map(c=><button type="button" aria-label={c} aria-pressed={editor.accent===c} key={c} className={"swatch "+c} onClick={()=>edit({...editor,accent:c})}>{editor.accent===c?"✓":""}</button>)}</div>
        <h2>Launch list</h2>
        {editor.actions.map((a,i)=><div className="row" key={i}>
          <small>{a.kind==="package"?"APP":a.kind.toUpperCase()}</small>
          <input aria-label={a.kind+" "+(i+1)} required readOnly={a.kind!=="web"} placeholder="https://example.com" value={a.kind==="package"?label(a):a.target} title={a.kind==="package"?label(a):a.target}
            onChange={e=>edit({...editor,actions:editor.actions.map((s,j)=>i===j?{...s,target:e.target.value}:s)})}/>
          <button type="button" aria-label={"Remove action "+(i+1)} onClick={()=>edit({...editor,actions:editor.actions.filter((_,j)=>i!==j)})}>−</button>
        </div>)}
        {editor.actions.length<15 && <div className="row">
          <button type="button" onClick={listApps}>＋ Application</button>
          <button type="button" onClick={()=>edit({...editor,actions:[...editor.actions,{kind:"web",target:""}]})}>＋ Website</button>
        </div>}
        {pick&&<div className="picker">
          <div className="row"><input id="search" autoFocus placeholder="Search apps" value={query} onChange={e=>search(e.target.value)}/>
            <button type="button" onClick={()=>send("pick-app")}>Browse…</button><button type="button" onClick={()=>setPick(false)}>Close</button></div>
          <div className="app-caption">{query.trim()?"Search results":"Top apps"} · {hits.length} {apps.length>9&&!query.trim()?" / Search for more":""}</div>
          <div className="matches">{scanning?<p>Finding Windows apps…</p>:!hits.length?<p>No matching apps. Use Browse to add an executable.</p>:hits.map(a=><button type="button" key={a.target} title={a.name} aria-label={a.name}
           disabled={editor.actions.some(x=>x.target===a.target)} onClick={()=>{edit({...editor,actions:[...editor.actions,{kind:a.kind,target:a.target}]});setPick(false)}}>
            <img width="36" height="36" src={a.icon} alt="" /></button>)}</div>
        </div>}
        {message}
        {removing?<div><p>Delete this mode? Your apps and files will stay in place.</p><div className="row">
          <button disabled={busy} type="button" onClick={()=>confirmRemove(false)}>Cancel</button>
          <button disabled={busy} type="button" className="danger" onClick={()=>perform(async()=>{await request("/"+editor.id,"DELETE");await reload();open(null)})}>Confirm delete</button></div></div>
          :<div className="line footer">{editor.id?<button className="danger" type="button" disabled={busy} onClick={()=>confirmRemove(true)}>Delete</button>:<span/>}
          <button disabled={busy||pick||!editor.actions.length} type="submit" className="primary">Save mode</button></div>}
      </form></div>}
  </main>
}
createRoot(document.getElementById("root")!).render(<Dashboard/>);
