# Önerilen tema renklerinin WCAG kontrast oranları (BM denemesi)
function Lin([double]$c) { $c = $c / 255.0; if ($c -le 0.03928) { $c / 12.92 } else { [Math]::Pow(($c + 0.055) / 1.055, 2.4) } }
function Lum([string]$hex) { $r=[Convert]::ToInt32($hex.Substring(1,2),16); $g=[Convert]::ToInt32($hex.Substring(3,2),16); $b=[Convert]::ToInt32($hex.Substring(5,2),16); 0.2126*(Lin $r)+0.7152*(Lin $g)+0.0722*(Lin $b) }
function Ratio([string]$a, [string]$b) { $la = Lum $a; $lb = Lum $b; $hi=[Math]::Max($la,$lb); $lo=[Math]::Min($la,$lb); [Math]::Round(($hi+0.05)/($lo+0.05),2) }
$dark = @{ Background='#1B1C20'; Surface='#23252B'; Raised='#2C2F36'; Hover='#353943'; Input='#191A1E'; Border='#3E424C'; Text='#E8E9ED'; Muted='#A0A4AE'; Accent='#5B8CFF'; AccentText='#0B1020'; Danger='#FF6B6B'; Success='#3CCB7F' }
$light = @{ Background='#F3F4F6'; Surface='#FFFFFF'; Raised='#FFFFFF'; Hover='#EEF0F3'; Input='#FFFFFF'; Border='#D5D9E0'; Text='#1F2328'; Muted='#5F6672'; Accent='#2F5BD8'; AccentText='#FFFFFF'; Danger='#C62F35'; Success='#1A7F49' }
foreach ($t in @(@('KOYU',$dark),@('ACIK',$light))) {
  $n=$t[0]; $p=$t[1]
  "$n Text/Background={0} Text/Raised={1} Muted/Background={2} Muted/Raised={3} AccentText/Accent={4} Danger/Surface={5} Accent/Surface={6} Border/Surface={7}" -f (Ratio $p.Text $p.Background),(Ratio $p.Text $p.Raised),(Ratio $p.Muted $p.Background),(Ratio $p.Muted $p.Raised),(Ratio $p.AccentText $p.Accent),(Ratio $p.Danger $p.Surface),(Ratio $p.Accent $p.Surface),(Ratio $p.Border $p.Surface)
}
