import { useState } from 'react';
import { Box, TextField } from '@mui/material';
import { isHexColor } from '../../theme/colorMath';

export function ColorField({
  id,
  label,
  pickLabel,
  invalidText,
  value,
  disabled = false,
  onChange,
}: {
  id: string;
  label: string;
  pickLabel: string;
  invalidText: string;
  value: string;
  disabled?: boolean;
  onChange: (hex: string) => void;
}) {
  const [typed, setTyped] = useState<string | null>(null);
  const text = typed ?? value;
  const invalid = typed !== null && !isHexColor(typed);

  return (
    <Box sx={{ display: 'flex', gap: 1.25, alignItems: 'flex-start', maxWidth: 340 }}>
      <TextField
        id={id}
        label={label}
        value={text}
        disabled={disabled}
        error={invalid}
        helperText={invalid ? invalidText : undefined}
        fullWidth
        slotProps={{
          htmlInput: { maxLength: 7, spellCheck: false, autoComplete: 'off' },
        }}
        onChange={(e) => {
          const next = e.target.value.trim();
          setTyped(next);
          if (isHexColor(next)) onChange(next.toLowerCase());
        }}
        onBlur={() => setTyped(null)}
      />
      <Box
        component="input"
        type="color"
        value={value}
        disabled={disabled}
        aria-label={pickLabel}
        onChange={(e: React.ChangeEvent<HTMLInputElement>) => {
          setTyped(null);
          onChange(e.target.value.toLowerCase());
        }}
        sx={{
          flexShrink: 0,
          width: 56,
          height: 56,
          p: 0.5,
          border: '1px solid',
          borderColor: 'divider',
          borderRadius: 1,
          bgcolor: 'background.paper',
          cursor: disabled ? 'default' : 'pointer',
          opacity: disabled ? 0.55 : 1,
        }}
      />
    </Box>
  );
}
