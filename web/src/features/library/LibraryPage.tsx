import { useSearchParams } from 'react-router'
import { PageHeader } from '../../components/Card'
import { Segmented } from '../../components/ui'
import { RatesPage } from '../rates/RatesPage'
import { UnpricedPage } from '../unpriced/UnpricedPage'
import { useProjectContext } from '../shell/ProjectContext'

type Tab = 'rates' | 'mapping'

/**
 * Library (spec 05 §4): the rates pricing this project and the mapping of unpriced types, on
 * one page with two tabs (`?tab=rates` | `mapping`). The old `/rates` and `/unpriced` routes
 * redirect here.
 */
export function LibraryPage() {
  const [params, setParams] = useSearchParams()
  const { estimate } = useProjectContext()
  const tab: Tab = params.get('tab') === 'mapping' ? 'mapping' : 'rates'
  const unpriced = estimate?.unpriced.length ?? 0
  return (
    <>
      <PageHeader
        title="Library"
        description="The rates that price this project, and the types that still need one."
        actions={
          <Segmented
            label="Library section"
            size="md"
            value={tab}
            onChange={(t) => setParams(t === 'rates' ? {} : { tab: t }, { replace: true })}
            options={[
              { value: 'rates', label: 'Rates' },
              {
                value: 'mapping',
                label: (
                  <>
                    Mapping{unpriced > 0 && <span className="num ml-1.5 text-muted">{unpriced}</span>}
                  </>
                ),
              },
            ]}
          />
        }
      />
      {tab === 'rates' ? <RatesPage bare /> : <UnpricedPage bare />}
    </>
  )
}
