import {useState} from 'react';
import {afterEach,expect,test,vi} from 'vitest';
import {act,fireEvent,render,screen,waitFor} from '@testing-library/react';
import {createMemoryRouter,RouterProvider} from 'react-router-dom';
import {useDraftSession} from './DraftSession';
import {clearCsrf} from '../../core-api';

afterEach(()=>{vi.unstubAllGlobals();clearCsrf();});
function Harness(){const [values,setValues]=useState<Record<string,string>>({name:''});const draft=useDraftSession(values,setValues,true);const [done,setDone]=useState(false);return <>{draft.ui}<input aria-label="Draft name" disabled={!draft.ready} value={values.name} onChange={e=>setValues({name:e.target.value})}/><button disabled={!draft.ready} onClick={()=>{void draft.save().then(()=>setDone(true));}}>Save</button>{done&&<span>Flush complete</span>}</>;}
test('explicit save flushes edits made while the first autosave is in flight',async()=>{
  let release:(r:Response)=>void=()=>{};const writes:Record<string,string>[]=[];vi.stubGlobal('fetch',vi.fn(async(url:string,init?:RequestInit)=>{
    if(url.endsWith('/csrf'))return new Response('{"token":"synthetic-csrf"}');
    if(url.includes('/drafts/latest'))return new Response(null,{status:204});
    if(init?.method==='POST'||init?.method==='PUT'){const fields=(JSON.parse(String(init.body)) as {fields:Record<string,string>}).fields;writes.push(fields);if(writes.length===1)return await new Promise<Response>(r=>{release=r;});return new Response(JSON.stringify({id:'draft',version:writes.length,fields,updatedAt:'2026-12-16T01:00:00Z'}));}
    throw new Error('Unexpected request');
  }));render(<RouterProvider router={createMemoryRouter([{path:'/',element:<Harness/>}])}/>);
  await waitFor(()=>expect(screen.getByLabelText('Draft name')).toBeEnabled());fireEvent.change(screen.getByLabelText('Draft name'),{target:{value:'first'}});fireEvent.click(screen.getByText('Save'));await waitFor(()=>expect(writes).toHaveLength(1));fireEvent.change(screen.getByLabelText('Draft name'),{target:{value:'latest'}});
  await act(async()=>{release(new Response(JSON.stringify({id:'draft',version:1,fields:{name:'first'},updatedAt:'2026-12-16T01:00:00Z'})));});await screen.findByText('Flush complete');expect(writes.map(w=>w.name)).toEqual(['first','latest']);expect(screen.getByRole('status')).toHaveTextContent('Đã lưu bản nháp');
});
