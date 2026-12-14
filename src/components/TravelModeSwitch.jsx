import { TRAVEL_MODES } from '../utils/travelModes'
import Icon from './Icon'

/**
 * Segmented switch between walking, cycling and driving. Native radio inputs
 * keep keyboard (arrow keys) and screen reader behaviour.
 *
 * @param {{ value: string, onChange: (mode: string) => void,
 *   disabled?: boolean }} props
 */
function TravelModeSwitch({ value, onChange, disabled = false }) {
  return (
    <fieldset className="travel-mode-switch" disabled={disabled}>
      <legend className="visually-hidden">Способ передвижения</legend>
      {TRAVEL_MODES.map((mode) => (
        <label
          key={mode.id}
          className={`travel-mode-option${value === mode.id ? ' is-active' : ''}`}
        >
          <input
            type="radio"
            name="travel-mode"
            value={mode.id}
            checked={value === mode.id}
            onChange={() => onChange(mode.id)}
          />
          <Icon name={mode.icon} />
          <span>{mode.label}</span>
        </label>
      ))}
    </fieldset>
  )
}

export default TravelModeSwitch
