import { renderToString } from 'react-dom/server';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { NoBranchEmptyState } from './StateViews';

describe('NoBranchEmptyState', () => {
  it('explains there are no branches and links to Setup', () => {
    const html = renderToString(
      <MemoryRouter>
        <NoBranchEmptyState />
      </MemoryRouter>,
    );

    expect(html).toContain('No branches yet');
    expect(html).toContain('Create a branch in Setup');
    expect(html).toContain('href="/setup"');
  });
});
