import {render,screen} from '@testing-library/react';
import {describe,it,expect} from 'vitest';
import {QueryState} from './shared';

describe('asynchronous query accessibility',()=>{
  it('labels the progressbar itself and keeps generic containers unnamed',()=>{
    render(<QueryState pending/>);expect(screen.getByRole('progressbar',{name:'Đang tải dữ liệu'})).toBeInTheDocument();
    expect(document.querySelector('[aria-label="Đang tải dữ liệu"]:not([role])')).toBeNull();
  });
});
