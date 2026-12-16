import { describe, expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'
import { ConnectorHosts } from '../../types/contracts'
import { FeedList } from './ChangeFeed'

describe('FeedList', () => {
  it('names Revit by default when there are no changes yet', () => {
    render(<FeedList rows={[]} now={Date.now()} />)
    expect(screen.getByText('Changes from Revit show up here as you model.')).toBeInTheDocument()
  })

  it('names Rhino on a Rhino project', () => {
    render(<FeedList rows={[]} now={Date.now()} host={ConnectorHosts.Rhino} />)
    expect(screen.getByText('Changes from Rhino show up here as you model.')).toBeInTheDocument()
  })
})
